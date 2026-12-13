using Microsoft.EntityFrameworkCore;
using TechStore.Data;
using TechStore.Models;
using TechStore.ViewModels;

namespace TechStore.Services;

/// <summary>
/// Service de commande : implémente UC01 « Passer une commande » (diagrammes d'activité et de séquence).
/// Toute la confirmation est atomique : en cas d'échec, rollback et aucune commande n'est créée.
/// </summary>
public class CommandeService : ICommandeService
{
    public const decimal SeuilLivraisonGratuite = 1000m;
    public const decimal FraisLivraisonStandard = 49m;

    private readonly TechStoreDbContext _db;
    private readonly IStockService _stock;
    private readonly ILogger<CommandeService> _log;
    private readonly IPaiementStripeService _stripe;
    private readonly IPromoService _promos;

    public CommandeService(TechStoreDbContext db, IStockService stock, ILogger<CommandeService> log, IPaiementStripeService stripe, IPromoService promos)
    {
        _promos = promos;
        _db = db;
        _stock = stock;
        _log = log;
        _stripe = stripe;
    }

    public static decimal CalculerFrais(decimal sousTotal) => sousTotal >= SeuilLivraisonGratuite || sousTotal == 0 ? 0 : FraisLivraisonStandard;

    public async Task<ResultatCommande> ConfirmerAsync(string utilisateurId, CheckoutViewModel saisie)
    {
        var parCarte = saisie.ModePaiement == ModePaiement.Carte;
        if (parCarte && !_stripe.Disponible)
            return new(false, "Le paiement par carte est momentanément indisponible. Choisissez le paiement à la livraison.", null);

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            // 1. Début transaction + lecture du panier et des prix actuels
            var panier = await _db.Paniers.Include(p => p.Lignes).ThenInclude(l => l.Produit)
                .FirstOrDefaultAsync(p => p.UtilisateurId == utilisateurId);
            if (panier is null || panier.Lignes.Count == 0)
                return new(false, "Votre panier est vide.", null);

            // 2. RG03 — le serveur recalcule les prix et le total
            foreach (var l in panier.Lignes)
            {
                if (l.Produit is null || !l.Produit.Actif)
                    return new(false, $"Un article de votre panier n'est plus disponible.", null);
                if (l.Produit.Stock < l.Quantite)
                    return new(false, $"Stock insuffisant pour « {l.Produit.Nom} » ({l.Produit.Stock} disponible(s)).", null);
            }

            // Prix promotionnel figé au moment de la commande (RG03).
            var maintenant = DateTime.UtcNow;
            var prix = panier.Lignes.ToDictionary(l => l.Id, l => l.Produit!.PromoActive(maintenant) ? l.Produit.PrixPromo!.Value : l.Produit.Prix);
            var sousTotal = panier.Lignes.Sum(l => prix[l.Id] * l.Quantite);

            // 3. Code promo revérifié côté serveur, puis consommé de façon atomique (nombre d'utilisations limité).
            var promo = await _promos.EvaluerAsync(panier.CodePromo, sousTotal);
            if (promo.Refus is not null)
            {
                panier.CodePromo = null;
                await _db.SaveChangesAsync();
                await tx.CommitAsync();
                return new(false, promo.Refus + " Il a été retiré de votre panier.", null);
            }
            if (promo.Code is not null)
            {
                var pris = await _db.CodesPromo
                    .Where(c => c.Id == promo.Code.Id && c.Actif && (c.UtilisationsMax == null || c.Utilisations < c.UtilisationsMax))
                    .ExecuteUpdateAsync(s => s.SetProperty(c => c.Utilisations, c => c.Utilisations + 1));
                if (pris != 1)
                {
                    await tx.RollbackAsync();
                    return new(false, $"Le code {promo.Code.Code} vient d'atteindre son nombre d'utilisations.", null);
                }
            }
            var remise = promo.Remise;
            var frais = CalculerFrais(sousTotal - remise);
            var numero = $"TS-{DateTime.UtcNow:yyMMdd}-{Random.Shared.Next(100, 999)}{Random.Shared.Next(10, 99)}";

            // 4. RG04 — décrément atomique du stock dans la transaction
            foreach (var l in panier.Lignes)
            {
                if (!await _stock.DecrementerAsync(l.ProduitId, l.Quantite, $"Commande {numero}"))
                {
                    await tx.RollbackAsync();
                    return new(false, $"« {l.Produit!.Nom} » vient d'être commandé par un autre client : stock insuffisant.", null);
                }
            }

            // 5. Enregistrer la commande et ses lignes figées
            var commande = new Commande
            {
                Numero = numero,
                UtilisateurId = utilisateurId,
                Date = DateTime.UtcNow,
                // Carte : la commande attend la confirmation de Stripe ; le stock est réservé pendant ce délai.
                Statut = parCarte ? StatutCommande.AttentePaiement : StatutCommande.Confirmee,
                NomLivraison = saisie.NomComplet.Trim(),
                AdresseLivraison = saisie.Adresse.Trim(),
                VilleLivraison = saisie.Ville.Trim(),
                TelephoneLivraison = saisie.Telephone.Trim(),
                FraisLivraison = frais,
                CodePromo = promo.Code?.Code,
                Remise = remise,
                Total = sousTotal - remise + frais,
                Lignes = panier.Lignes.Select(l => new LigneCommande
                {
                    ProduitId = l.ProduitId,
                    NomProduit = l.Produit!.Nom,
                    Quantite = l.Quantite,
                    PrixUnitaire = prix[l.Id]
                }).ToList(),
                Paiement = new Paiement
                {
                    Mode = saisie.ModePaiement,
                    Statut = StatutPaiement.EnAttente,
                    Reference = "TS-" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant()
                }
            };
            _db.Commandes.Add(commande);

            // 6. RG05 — une commande confirmée vide le panier
            _db.LignesPanier.RemoveRange(panier.Lignes);
            panier.CodePromo = null;

            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            _log.LogInformation("Commande {Numero} confirmée ({Total} MAD).", commande.Numero, commande.Total);
            return new(true, null, commande);
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _log.LogError(ex, "Échec de confirmation de commande.");
            return new(false, "Une erreur est survenue : la commande n'a pas été enregistrée. Réessayez.", null);
        }
    }

    /// <summary>RG06 — transitions autorisées uniquement.</summary>
    private static bool TransitionAutorisee(StatutCommande de, StatutCommande vers) => (de, vers) switch
    {
        (StatutCommande.Confirmee, StatutCommande.EnPreparation) => true,
        (StatutCommande.EnPreparation, StatutCommande.Expediee) => true,
        (StatutCommande.Expediee, StatutCommande.Livree) => true,
        (StatutCommande.Confirmee or StatutCommande.EnPreparation or StatutCommande.AttentePaiement, StatutCommande.Annulee) => true,
        _ => false
    };

    public static IEnumerable<StatutCommande> StatutsSuivants(StatutCommande de) =>
        Enum.GetValues<StatutCommande>().Where(s => TransitionAutorisee(de, s));

    public async Task<ResultatOperation> ChangerStatutAsync(int commandeId, StatutCommande nouveau)
    {
        await using var tx = await _db.Database.BeginTransactionAsync();
        var c = await _db.Commandes.Include(x => x.Lignes).Include(x => x.Paiement).FirstOrDefaultAsync(x => x.Id == commandeId);
        if (c is null) return ResultatOperation.Echec("Commande introuvable.");
        if (!TransitionAutorisee(c.Statut, nouveau))
            return ResultatOperation.Echec($"Transition interdite : {c.Statut.Libelle()} → {nouveau.Libelle()}.");

        if (nouveau == StatutCommande.Annulee)
        {
            if (c.Paiement is { Mode: ModePaiement.Carte, Statut: StatutPaiement.Accepte, StripePaymentIntentId: not null })
            {
                // Carte déjà débitée : remboursement réel chez Stripe AVANT d'annuler. En cas d'échec, rien ne change.
                var remb = await _stripe.RembourserAsync(c, "annulation");
                if (!remb.Succes) return remb;
            }
            else if (c.Statut == StatutCommande.AttentePaiement && c.Paiement is not null)
            {
                await _stripe.ExpirerSessionAsync(c.Paiement);   // la page de paiement est fermée
                c.Paiement.Statut = StatutPaiement.Refuse;
            }
            else if (c.Paiement is { Statut: StatutPaiement.Accepte })
            {
                c.Paiement.Statut = StatutPaiement.Rembourse;
            }
            await _stock.ReintegrerAsync(c);
        }
        if (nouveau == StatutCommande.Expediee) c.DateExpedition ??= DateTime.UtcNow;
        if (nouveau == StatutCommande.Livree && c.Paiement is { Statut: StatutPaiement.EnAttente })
            c.Paiement.Statut = StatutPaiement.Accepte; // paiement encaissé à la livraison

        c.Statut = nouveau;
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return ResultatOperation.Ok($"Commande {c.Numero} : {nouveau.Libelle()}.");
    }

    public async Task<ResultatOperation> AnnulerAsync(int commandeId, string utilisateurId, bool estAdmin)
    {
        var c = await ObtenirAsync(commandeId, utilisateurId, estAdmin);
        if (c is null) return ResultatOperation.Echec("Commande introuvable.");
        if (!c.PeutEtreAnnulee) return ResultatOperation.Echec("Cette commande est déjà expédiée : elle ne peut plus être annulée.");
        return await ChangerStatutAsync(commandeId, StatutCommande.Annulee);
    }

    /// <summary>RG09 — une commande n'est accessible qu'à son propriétaire ou à l'administrateur.</summary>
    public Task<Commande?> ObtenirAsync(int commandeId, string utilisateurId, bool estAdmin) =>
        _db.Commandes.AsNoTracking()
            .Include(c => c.Lignes).ThenInclude(l => l.Produit).ThenInclude(p => p!.Categorie)
            .Include(c => c.Paiement).ThenInclude(p => p!.Transactions).Include(c => c.Utilisateur).Include(c => c.Notes)
            .FirstOrDefaultAsync(c => c.Id == commandeId && (estAdmin || c.UtilisateurId == utilisateurId));
}
