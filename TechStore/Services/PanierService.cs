using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using TechStore.Data;
using TechStore.Models;

namespace TechStore.Services;

/// <summary>
/// Panier persistant : rattaché au client connecté, ou à un cookie anonyme pour le visiteur (3.2 — parcours de référence).
/// À la connexion, le panier invité est fusionné dans celui du client.
/// </summary>
public class PanierService : IPanierService
{
    public const string CookiePanier = "ts_panier";
    private readonly TechStoreDbContext _db;
    private readonly IHttpContextAccessor _http;
    private readonly IPromoService _promos;

    public PanierService(TechStoreDbContext db, IHttpContextAccessor http, IPromoService promos)
    {
        _promos = promos;
        _db = db;
        _http = http;
    }

    private HttpContext Ctx => _http.HttpContext ?? throw new InvalidOperationException("Aucun contexte HTTP.");
    private string? UtilisateurId => Ctx.User.FindFirstValue(ClaimTypes.NameIdentifier);

    private IQueryable<Panier> Requete() =>
        _db.Paniers.Include(p => p.Lignes).ThenInclude(l => l.Produit).ThenInclude(pr => pr!.Categorie);

    public async Task<Panier?> ObtenirAsync()
    {
        if (UtilisateurId is { } uid)
            return await Requete().FirstOrDefaultAsync(p => p.UtilisateurId == uid);

        var cle = Ctx.Request.Cookies[CookiePanier];
        return cle is null ? null : await Requete().FirstOrDefaultAsync(p => p.CleAnonyme == cle && p.UtilisateurId == null);
    }

    private async Task<Panier> ObtenirOuCreerAsync()
    {
        var panier = await ObtenirAsync();
        if (panier is not null) return panier;

        panier = new Panier { UtilisateurId = UtilisateurId };
        if (UtilisateurId is null)
        {
            var cle = Guid.NewGuid().ToString("N");
            panier.CleAnonyme = cle;
            Ctx.Response.Cookies.Append(CookiePanier, cle, new CookieOptions
            {
                HttpOnly = true, Secure = true, SameSite = SameSiteMode.Lax, IsEssential = true,
                Expires = DateTimeOffset.UtcNow.AddDays(30)
            });
        }
        _db.Paniers.Add(panier);
        return panier;
    }

    // Appelé par le menu sur chaque page : une seule somme SQL, sans charger le panier ni ses produits.
    public async Task<int> CompterArticlesAsync()
    {
        IQueryable<Panier> paniers;
        if (UtilisateurId is { } uid) paniers = _db.Paniers.Where(p => p.UtilisateurId == uid);
        else if (Ctx.Request.Cookies[CookiePanier] is { } cle) paniers = _db.Paniers.Where(p => p.CleAnonyme == cle && p.UtilisateurId == null);
        else return 0;
        return await paniers.SelectMany(p => p.Lignes).SumAsync(l => (int?)l.Quantite) ?? 0;
    }

    public async Task<ResultatOperation> AjouterAsync(int produitId, int quantite = 1)
    {
        if (quantite < 1) return ResultatOperation.Echec("La quantité doit être strictement positive.");

        var produit = await _db.Produits.FirstOrDefaultAsync(p => p.Id == produitId && p.Actif);
        if (produit is null) return ResultatOperation.Echec("Ce produit n'est plus disponible.");

        var panier = await ObtenirOuCreerAsync();
        var ligne = panier.Lignes.FirstOrDefault(l => l.ProduitId == produitId);
        var voulu = (ligne?.Quantite ?? 0) + quantite;
        if (voulu > produit.Stock)
            return ResultatOperation.Echec(produit.Stock == 0
                ? $"« {produit.Nom} » est en rupture de stock."
                : $"Stock insuffisant : {produit.Stock} unité(s) disponible(s) pour « {produit.Nom} ».");

        if (ligne is null) panier.Lignes.Add(new LignePanier { ProduitId = produitId, Quantite = quantite });
        else ligne.Quantite = voulu;
        panier.DateMaj = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return ResultatOperation.Ok($"« {produit.Nom} » a été ajouté au panier.");
    }

    public async Task<ResultatOperation> ModifierQuantiteAsync(int produitId, int quantite)
    {
        var panier = await ObtenirAsync();
        var ligne = panier?.Lignes.FirstOrDefault(l => l.ProduitId == produitId);
        if (panier is null || ligne is null) return ResultatOperation.Echec("Article introuvable dans le panier.");

        if (quantite <= 0)
        {
            _db.LignesPanier.Remove(ligne);
        }
        else
        {
            if (quantite > ligne.Produit!.Stock)
                return ResultatOperation.Echec($"Stock insuffisant : {ligne.Produit.Stock} unité(s) disponible(s).");
            ligne.Quantite = quantite;
        }
        panier.DateMaj = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return ResultatOperation.Ok("Panier mis à jour.");
    }

    public async Task RetirerAsync(int produitId)
    {
        var panier = await ObtenirAsync();
        var ligne = panier?.Lignes.FirstOrDefault(l => l.ProduitId == produitId);
        if (ligne is null) return;
        _db.LignesPanier.Remove(ligne);
        await _db.SaveChangesAsync();
    }

    public async Task<ResultatOperation> AppliquerCodeAsync(string? code)
    {
        var panier = await ObtenirAsync();
        if (panier is null || panier.Lignes.Count == 0) return ResultatOperation.Echec("Votre panier est vide.");
        if (string.IsNullOrWhiteSpace(code) || code.Length > 30) return ResultatOperation.Echec("Saisissez un code promo valide.");
        var e = await _promos.EvaluerAsync(code, panier.Total);
        if (e.Code is null || e.Refus is not null) return ResultatOperation.Echec(e.Refus ?? "Code inconnu.");
        panier.CodePromo = e.Code.Code;
        await _db.SaveChangesAsync();
        return ResultatOperation.Ok($"Code {e.Code.Code} appliqué : {e.Remise.Mad()} de remise.");
    }

    public async Task RetirerCodeAsync()
    {
        var panier = await ObtenirAsync();
        if (panier?.CodePromo is null) return;
        panier.CodePromo = null;
        await _db.SaveChangesAsync();
    }

    public async Task FusionnerPanierInviteAsync(string utilisateurId)
    {
        var cle = Ctx.Request.Cookies[CookiePanier];
        if (cle is null) return;

        var invite = await _db.Paniers.Include(p => p.Lignes)
            .FirstOrDefaultAsync(p => p.CleAnonyme == cle && p.UtilisateurId == null);
        Ctx.Response.Cookies.Delete(CookiePanier);
        if (invite is null) return;

        var client = await _db.Paniers.Include(p => p.Lignes).FirstOrDefaultAsync(p => p.UtilisateurId == utilisateurId);
        if (client is null)
        {
            invite.UtilisateurId = utilisateurId;
            invite.CleAnonyme = null;
        }
        else
        {
            foreach (var l in invite.Lignes)
            {
                var existante = client.Lignes.FirstOrDefault(x => x.ProduitId == l.ProduitId);
                if (existante is null) client.Lignes.Add(new LignePanier { ProduitId = l.ProduitId, Quantite = l.Quantite });
                else existante.Quantite = Math.Max(existante.Quantite, l.Quantite);
            }
            client.CodePromo ??= invite.CodePromo;
            _db.Paniers.Remove(invite);
        }
        await _db.SaveChangesAsync();
    }
}
