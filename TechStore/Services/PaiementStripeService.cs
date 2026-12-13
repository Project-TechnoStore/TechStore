using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Stripe;
using Stripe.Checkout;
using TechStore.Data;
using TechStore.Infrastructure;
using TechStore.Models;

namespace TechStore.Services;

/// <summary>
/// Réglages Stripe. Les clés ne sont JAMAIS dans le code ni dans appsettings.json :
/// elles viennent des user-secrets (développement) ou de variables d'environnement (serveur).
/// </summary>
public sealed class StripeOptions
{
    public const string Section = "Stripe";

    /// <summary>Clé secrète de TEST (sk_test_…). Une clé live est refusée : ce site ne traite pas d'argent réel.</summary>
    public string? SecretKey { get; set; }

    /// <summary>Secret de signature du webhook (whsec_…).</summary>
    public string? WebhookSecret { get; set; }

    /// <summary>Adresse publique du site, utilisée pour les retours depuis Stripe (jamais l'en-tête Host de la requête).</summary>
    public string UrlSite { get; set; } = "http://localhost:5037";

    /// <summary>Durée de réservation du stock pendant le paiement (minimum Stripe : 30 minutes).</summary>
    public int DureeSessionMinutes { get; set; } = 30;

    /// <summary>
    /// Banque de démonstration intégrée (cartes de test uniquement) quand aucune clé Stripe n'est enregistrée.
    /// Forcée à false hors environnement Development (voir Program.cs) : elle ne doit jamais tourner en production.
    /// </summary>
    public bool BanqueDemo { get; set; } = true;

    public bool Configure => SecretKey is { Length: > 20 } && SecretKey.StartsWith("sk_test_", StringComparison.Ordinal)
                             || SecretKey is { Length: > 20 } && SecretKey.StartsWith("rk_test_", StringComparison.Ordinal);
}

public interface IPaiementStripeService
{
    bool Disponible { get; }

    /// <summary>Crée la page de paiement Stripe pour une commande en attente et renvoie son adresse.</summary>
    Task<(bool Succes, string? Url, string? Erreur)> CreerSessionAsync(int commandeId, string origine, CancellationToken ct = default);

    /// <summary>Vérifie une session auprès de Stripe (montant, devise, commande) et confirme la commande si elle est payée.</summary>
    Task<Commande?> VerifierSessionAsync(string sessionId, string? utilisateurId, CancellationToken ct = default);

    /// <summary>Traite un événement webhook après vérification de sa signature. Renvoie false si la signature est invalide.</summary>
    Task<bool> TraiterWebhookAsync(string json, string? signature, CancellationToken ct = default);

    /// <summary>Rembourse intégralement le paiement par carte d'une commande.</summary>
    Task<ResultatOperation> RembourserAsync(Commande commande, string origine, CancellationToken ct = default);

    /// <summary>Ferme la page de paiement d'une commande annulée avant paiement (sans erreur si elle est déjà fermée).</summary>
    Task ExpirerSessionAsync(Paiement paiement, CancellationToken ct = default);

    /// <summary>Contrôle les commandes restées en attente au-delà du délai : confirme les payées, annule les autres.</summary>
    Task ReconcilierAsync(CancellationToken ct = default);

    /// <summary>Vrai quand les paiements passent par la banque de démonstration intégrée (pas de clé Stripe).</summary>
    bool ModeDemo { get; }

    /// <summary>Banque de démonstration : traite une carte de test. Aucune donnée de carte n'est conservée.</summary>
    Task<ResultatDemo> PayerDemoAsync(string sessionId, string? utilisateurId, string numero, string expiration, string cvc, CancellationToken ct = default);

    /// <summary>Banque de démonstration : réponse à l'authentification 3-D Secure simulée.</summary>
    Task<ResultatDemo> AuthentifierDemoAsync(string sessionId, string? utilisateurId, bool approuve, CancellationToken ct = default);
}

public enum EtapeDemo { Erreur, Refusee, Authentification, Payee }
public sealed record ResultatDemo(EtapeDemo Etape, string? Message, int? CommandeId = null);

public sealed class PaiementStripeService : IPaiementStripeService
{
    private const string Devise = "mad";
    private readonly TechStoreDbContext _db;
    private readonly IStockService _stock;
    private readonly StripeOptions _opt;
    private readonly ILogger<PaiementStripeService> _log;
    private readonly StripeClient? _client;

    public PaiementStripeService(TechStoreDbContext db, IStockService stock, IOptions<StripeOptions> opt, ILogger<PaiementStripeService> log)
    {
        _db = db; _stock = stock; _opt = opt.Value; _log = log;
        if (_opt.Configure) _client = new StripeClient(_opt.SecretKey);
    }

    public bool Disponible => _client is not null || _opt.BanqueDemo;
    public bool ModeDemo => _client is null && _opt.BanqueDemo;
    private const string PrefixeDemo = "demo_";
    private static string IdDemo(string type) => $"{PrefixeDemo}{type}_{Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16)).ToLowerInvariant()}";

    private static long EnCentimes(decimal montant) => (long)Math.Round(montant * 100m, MidpointRounding.AwayFromZero);

    public async Task<(bool Succes, string? Url, string? Erreur)> CreerSessionAsync(int commandeId, string origine, CancellationToken ct = default)
    {
        if (!Disponible) return (false, null, "Le paiement par carte est momentanément indisponible.");

        var c = await _db.Commandes.Include(x => x.Lignes).Include(x => x.Paiement)
            .FirstOrDefaultAsync(x => x.Id == commandeId, ct);
        if (c?.Paiement is null || c.Statut != StatutCommande.AttentePaiement)
            return (false, null, "Cette commande n'attend pas de paiement.");

        // Banque de démonstration : page de paiement interne (session déjà ouverte réutilisée).
        if (c.Paiement.StripeSessionId?.StartsWith(PrefixeDemo, StringComparison.Ordinal) == true)
            return (true, $"/paiement/demo/{c.Paiement.StripeSessionId}", null);
        if (_client is null)
        {
            c.Paiement.StripeSessionId = IdDemo("cs");
            c.Paiement.Reference = c.Numero;
            Journaliser(c.Paiement, TypeTransaction.SessionCreee, c.Total, c.Paiement.StripeSessionId, null, origine, "Page de paiement ouverte (banque de démonstration)");
            await _db.SaveChangesAsync(ct);
            return (true, $"/paiement/demo/{c.Paiement.StripeSessionId}", null);
        }

        var service = new SessionService(_client);

        // Une page déjà ouverte et toujours valide est réutilisée (pas de double paiement).
        if (c.Paiement.StripeSessionId is not null)
        {
            var existante = await service.GetAsync(c.Paiement.StripeSessionId, cancellationToken: ct);
            if (existante.Status == "open") return (true, existante.Url, null);
            if (existante.PaymentStatus == "paid") return (false, null, "Cette commande est déjà payée.");
            return (false, null, "Le délai de paiement est dépassé : la commande a été annulée.");
        }

        // Montants pris dans la commande enregistrée (prix figés côté serveur), jamais dans le formulaire.
        var lignes = c.Lignes.Select(l => new SessionLineItemOptions
        {
            Quantity = l.Quantite,
            PriceData = new SessionLineItemPriceDataOptions
            {
                Currency = Devise,
                UnitAmount = EnCentimes(l.PrixUnitaire),
                ProductData = new SessionLineItemPriceDataProductDataOptions { Name = l.NomProduit }
            }
        }).ToList();
        if (c.Remise > 0)
        {
            // Avec un code promo, les articles sont regroupés sur une ligne au montant remisé : le total Stripe reste égal au total de la commande.
            lignes = new List<SessionLineItemOptions> { new()
            {
                Quantity = 1,
                PriceData = new SessionLineItemPriceDataOptions
                {
                    Currency = Devise,
                    UnitAmount = EnCentimes(c.Total - c.FraisLivraison),
                    ProductData = new SessionLineItemPriceDataProductDataOptions
                    {
                        Name = $"Articles de la commande {c.Numero} ({c.Lignes.Sum(l => l.Quantite)}), code {c.CodePromo} inclus"
                    }
                }
            } };
        }
        if (c.FraisLivraison > 0)
            lignes.Add(new SessionLineItemOptions
            {
                Quantity = 1,
                PriceData = new SessionLineItemPriceDataOptions
                {
                    Currency = Devise, UnitAmount = EnCentimes(c.FraisLivraison),
                    ProductData = new SessionLineItemPriceDataProductDataOptions { Name = "Livraison" }
                }
            });

        var site = _opt.UrlSite.TrimEnd('/');
        var options = new SessionCreateOptions
        {
            Mode = "payment",
            LineItems = lignes,
            Locale = "fr",
            ClientReferenceId = c.Id.ToString(),
            // Seule donnée envoyée à Stripe : le numéro de commande (ni nom, ni adresse, ni téléphone).
            Metadata = new Dictionary<string, string> { ["commandeId"] = c.Id.ToString(), ["numero"] = c.Numero },
            PaymentIntentData = new SessionPaymentIntentDataOptions
            {
                Description = $"TechStore {c.Numero}",
                Metadata = new Dictionary<string, string> { ["commandeId"] = c.Id.ToString(), ["numero"] = c.Numero }
            },
            SuccessUrl = $"{site}/paiement/succes?session_id={{CHECKOUT_SESSION_ID}}",
            CancelUrl = $"{site}/paiement/annule/{c.Id}",
            ExpiresAt = DateTime.UtcNow.AddMinutes(Math.Max(30, _opt.DureeSessionMinutes))
        };

        try
        {
            // Clé d'idempotence : un double clic ou une nouvelle tentative réseau ne crée pas deux sessions.
            var session = await service.CreateAsync(options, new RequestOptions { IdempotencyKey = $"checkout-{c.Numero}" }, ct);
            if (session.AmountTotal != EnCentimes(c.Total))
            {
                _log.LogError("Montant Stripe incohérent pour {Numero} : {Stripe} ≠ {Attendu}.", c.Numero, session.AmountTotal, EnCentimes(c.Total));
                await service.ExpireAsync(session.Id, cancellationToken: ct);
                return (false, null, "Le montant n'a pas pu être vérifié. Aucun paiement n'a été demandé.");
            }
            c.Paiement.StripeSessionId = session.Id;
            c.Paiement.Reference = c.Numero;
            Journaliser(c.Paiement, TypeTransaction.SessionCreee, c.Total, session.Id, null, origine, "Redirection vers la page de paiement Stripe");
            await _db.SaveChangesAsync(ct);
            return (true, session.Url, null);
        }
        catch (StripeException ex)
        {
            _log.LogError("Création de session Stripe impossible pour {Numero} : {Code} {Message}", c.Numero, ex.StripeError?.Code, ex.Message);
            return (false, null, "Le service de paiement ne répond pas. Réessayez dans un instant.");
        }
    }

    public async Task<Commande?> VerifierSessionAsync(string sessionId, string? utilisateurId, CancellationToken ct = default)
    {
        if (_client is null || string.IsNullOrWhiteSpace(sessionId) || !sessionId.StartsWith("cs_", StringComparison.Ordinal) || sessionId.Length > 100)
            return null;

        var paiement = await _db.Paiements.Include(p => p.Commande)
            .FirstOrDefaultAsync(p => p.StripeSessionId == sessionId, ct);
        // La session doit appartenir à une commande de l'utilisateur connecté (pas de lecture de la commande d'un autre).
        if (paiement?.Commande is null || (utilisateurId is not null && paiement.Commande.UtilisateurId != utilisateurId)) return null;

        Session session;
        try { session = await new SessionService(_client).GetAsync(sessionId, cancellationToken: ct); }
        catch (StripeException ex)
        {
            _log.LogWarning("Lecture de la session {Session} impossible : {Message}", sessionId, ex.Message);
            return paiement.Commande;
        }
        await AppliquerSessionAsync(session, null, utilisateurId is null ? "système" : "client", ct);
        return paiement.Commande;
    }

    public async Task<bool> TraiterWebhookAsync(string json, string? signature, CancellationToken ct = default)
    {
        if (_client is null || string.IsNullOrEmpty(_opt.WebhookSecret) || string.IsNullOrEmpty(signature)) return false;

        Event evt;
        try
        {
            // Signature HMAC-SHA256 + horodatage (tolérance 5 min contre le rejeu).
            evt = EventUtility.ConstructEvent(json, signature, _opt.WebhookSecret, 300, throwOnApiVersionMismatch: false);
        }
        catch (StripeException)
        {
            _log.LogWarning("Webhook Stripe rejeté : signature invalide.");
            return false;
        }

        // Événement déjà traité : on répond OK sans rien refaire.
        if (await _db.TransactionsPaiement.AnyAsync(t => t.EvenementStripeId == evt.Id, ct)) return true;

        switch (evt.Type)
        {
            case EventTypes.CheckoutSessionCompleted:
            case EventTypes.CheckoutSessionAsyncPaymentSucceeded:
            case EventTypes.CheckoutSessionAsyncPaymentFailed:
            case EventTypes.CheckoutSessionExpired:
                if (evt.Data.Object is Session s)
                {
                    // On relit la session chez Stripe plutôt que de se fier au seul contenu de l'événement.
                    var fraiche = await new SessionService(_client).GetAsync(s.Id, cancellationToken: ct);
                    await AppliquerSessionAsync(fraiche, evt.Id, "webhook", ct);
                }
                break;
            case EventTypes.ChargeRefunded:
                if (evt.Data.Object is Charge charge) await AppliquerRemboursementExterneAsync(charge, evt.Id, ct);
                break;
        }
        return true;
    }

    /// <summary>Applique l'état réel d'une session Stripe à la commande. Idempotent.</summary>
    private async Task AppliquerSessionAsync(Session session, string? evenementId, string origine, CancellationToken ct)
    {
        var paiement = await _db.Paiements.Include(p => p.Commande).ThenInclude(c => c!.Lignes)
            .FirstOrDefaultAsync(p => p.StripeSessionId == session.Id, ct);
        if (paiement?.Commande is null)
        {
            _log.LogWarning("Session Stripe {Session} inconnue.", session.Id);
            return;
        }
        var c = paiement.Commande;

        if (session.PaymentStatus == "paid")
        {
            // Contrôles d'intégrité : bonne commande, bon montant, bonne devise.
            var valide = session.Metadata.TryGetValue("commandeId", out var id) && id == c.Id.ToString()
                         && session.AmountTotal == EnCentimes(c.Total)
                         && string.Equals(session.Currency, Devise, StringComparison.OrdinalIgnoreCase);
            if (!valide)
            {
                _log.LogError("Session {Session} payée mais incohérente avec la commande {Numero} : aucun changement.", session.Id, c.Numero);
                return;
            }

            // Transition atomique : seul le premier (page de retour ou webhook) confirme la commande.
            var confirmee = await _db.Commandes
                .Where(x => x.Id == c.Id && x.Statut == StatutCommande.AttentePaiement)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.Statut, StatutCommande.Confirmee), ct);

            paiement.StripePaymentIntentId = session.PaymentIntentId;
            if (confirmee == 1)
            {
                c.Statut = StatutCommande.Confirmee;
                paiement.Statut = StatutPaiement.Accepte;
                paiement.Date = DateTime.UtcNow;
                Journaliser(paiement, TypeTransaction.PaiementReussi, c.Total, session.PaymentIntentId, evenementId, origine, "Carte acceptée par Stripe");
                await _db.SaveChangesAsync(ct);
                _log.LogInformation("Commande {Numero} payée par carte.", c.Numero);
            }
            else if (c.Statut == StatutCommande.Annulee && paiement.Statut != StatutPaiement.Rembourse)
            {
                // Payée après annulation (cas limite) : remboursement automatique.
                await RembourserAsync(c, "système", ct);
            }
            else if (evenementId is not null)
            {
                Journaliser(paiement, TypeTransaction.PaiementReussi, c.Total, session.PaymentIntentId, evenementId, origine, "Confirmation déjà enregistrée");
                await _db.SaveChangesAsync(ct);
            }
            return;
        }

        if (session.Status == "expired" || session.PaymentStatus == "unpaid" && session.Status == "complete")
        {
            var type = session.Status == "expired" ? TypeTransaction.SessionExpiree : TypeTransaction.PaiementEchoue;
            await AnnulerNonPayeeAsync(c, paiement, type, evenementId, origine, ct);
        }
    }

    private async Task AnnulerNonPayeeAsync(Commande c, Paiement paiement, TypeTransaction type, string? evenementId, string origine, CancellationToken ct)
    {
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        var annulee = await _db.Commandes
            .Where(x => x.Id == c.Id && x.Statut == StatutCommande.AttentePaiement)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.Statut, StatutCommande.Annulee), ct);
        if (annulee == 1)
        {
            c.Statut = StatutCommande.Annulee;
            await _stock.ReintegrerAsync(c);            // le stock réservé est libéré
            paiement.Statut = StatutPaiement.Refuse;
        }
        Journaliser(paiement, type, c.Total, paiement.StripeSessionId, evenementId, origine,
            annulee == 1 ? "Commande annulée, stock libéré" : "Aucun changement");
        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task<ResultatOperation> RembourserAsync(Commande commande, string origine, CancellationToken ct = default)
    {
        var paiement = commande.Paiement ?? await _db.Paiements.FirstOrDefaultAsync(p => p.CommandeId == commande.Id, ct);
        if (paiement is null || paiement.Mode != ModePaiement.Carte || paiement.Statut != StatutPaiement.Accepte)
            return ResultatOperation.Echec("Seul un paiement par carte accepté peut être remboursé.");
        if (string.IsNullOrEmpty(paiement.StripePaymentIntentId))
            return ResultatOperation.Echec("Paiement sans identifiant de transaction (commande d'exemple) : remboursement impossible.");

        if (paiement.StripePaymentIntentId.StartsWith(PrefixeDemo, StringComparison.Ordinal))
        {
            // Paiement de la banque de démonstration : remboursement simulé, tracé comme un vrai.
            if (_db.Entry(paiement).State == EntityState.Detached) _db.Attach(paiement);
            paiement.Statut = StatutPaiement.Rembourse;
            var re = IdDemo("re");
            Journaliser(paiement, TypeTransaction.Remboursement, commande.Total, re, null, origine, "Remboursement effectué (banque de démonstration)");
            await _db.SaveChangesAsync(ct);
            return ResultatOperation.Ok($"Remboursement de {commande.Total.Mad()} effectué (banque de démonstration).");
        }
        if (_client is null) return ResultatOperation.Echec("Stripe n'est pas configuré : remboursement impossible.");

        try
        {
            var refund = await new RefundService(_client).CreateAsync(new RefundCreateOptions
            {
                PaymentIntent = paiement.StripePaymentIntentId,
                Reason = "requested_by_customer",
                Metadata = new Dictionary<string, string> { ["commandeId"] = commande.Id.ToString(), ["numero"] = commande.Numero }
            }, new RequestOptions { IdempotencyKey = $"refund-{commande.Numero}" }, ct);

            if (refund.Status is "failed" or "canceled")
                return ResultatOperation.Echec("Stripe a refusé le remboursement.");

            if (_db.Entry(paiement).State == EntityState.Detached) _db.Attach(paiement);
            paiement.Statut = StatutPaiement.Rembourse;
            Journaliser(paiement, TypeTransaction.Remboursement, refund.Amount / 100m, refund.Id, null, origine, $"Statut Stripe : {refund.Status}");
            await _db.SaveChangesAsync(ct);
            return ResultatOperation.Ok($"Remboursement de {commande.Total.Mad()} effectué (Stripe {refund.Id}).");
        }
        catch (StripeException ex)
        {
            _log.LogError("Remboursement Stripe impossible pour {Numero} : {Message}", commande.Numero, ex.Message);
            return ResultatOperation.Echec("Stripe n'a pas pu effectuer le remboursement : " + (ex.StripeError?.Message ?? "erreur inconnue") + ".");
        }
    }

    /// <summary>Remboursement fait depuis le tableau de bord Stripe : on aligne la commande.</summary>
    private async Task AppliquerRemboursementExterneAsync(Charge charge, string evenementId, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(charge.PaymentIntentId)) return;
        var paiement = await _db.Paiements.FirstOrDefaultAsync(p => p.StripePaymentIntentId == charge.PaymentIntentId, ct);
        if (paiement is null) return;
        if (charge.Refunded) paiement.Statut = StatutPaiement.Rembourse;
        Journaliser(paiement, TypeTransaction.Remboursement, charge.AmountRefunded / 100m, charge.Id, evenementId, "webhook",
            charge.Refunded ? "Remboursement total confirmé par Stripe" : "Remboursement partiel confirmé par Stripe");
        await _db.SaveChangesAsync(ct);
    }

    public async Task ExpirerSessionAsync(Paiement paiement, CancellationToken ct = default)
    {
        if (_client is null || paiement.StripeSessionId is null || paiement.StripeSessionId.StartsWith(PrefixeDemo, StringComparison.Ordinal)) return;
        try
        {
            var service = new SessionService(_client);
            var s = await service.GetAsync(paiement.StripeSessionId, cancellationToken: ct);
            if (s.Status == "open") await service.ExpireAsync(paiement.StripeSessionId, cancellationToken: ct);
        }
        catch (StripeException ex)
        {
            _log.LogWarning("Expiration de la session {Session} impossible : {Message}", paiement.StripeSessionId, ex.Message);
        }
    }

    public async Task ReconcilierAsync(CancellationToken ct = default)
    {
        var limite = DateTime.UtcNow.AddMinutes(-(Math.Max(30, _opt.DureeSessionMinutes) + 5));
        var enRetard = await _db.Paiements.Include(p => p.Commande).ThenInclude(c => c!.Lignes)
            .Where(p => p.Commande!.Statut == StatutCommande.AttentePaiement && p.Commande.Date < limite)
            .ToListAsync(ct);

        foreach (var p in enRetard)
        {
            if (p.StripeSessionId is null || _client is null || p.StripeSessionId.StartsWith(PrefixeDemo, StringComparison.Ordinal))
            {
                // Jamais redirigée vers Stripe : réservation libérée.
                await AnnulerNonPayeeAsync(p.Commande!, p, TypeTransaction.SessionExpiree, null, "système", ct);
                continue;
            }
            try
            {
                var s = await new SessionService(_client).GetAsync(p.StripeSessionId, cancellationToken: ct);
                if (s.Status == "open") s = await new SessionService(_client).ExpireAsync(s.Id, cancellationToken: ct);
                await AppliquerSessionAsync(s, null, "système", ct);
            }
            catch (StripeException ex)
            {
                _log.LogWarning("Contrôle de la session {Session} impossible : {Message}", p.StripeSessionId, ex.Message);
            }
        }
    }

    // ───────────── Banque de démonstration ─────────────
    // Cartes de test publiques (mêmes numéros que Stripe). Tout autre numéro est refusé sans être enregistré.
    private static readonly Dictionary<string, (string Marque, string Issue)> CartesTest = new()
    {
        ["4242424242424242"] = ("Visa", "ok"),
        ["5555555555554444"] = ("Mastercard", "ok"),
        ["4000002500003155"] = ("Visa", "3ds"),
        ["4000000000000002"] = ("Visa", "refus"),
        ["4000000000009995"] = ("Visa", "fonds"),
    };

    private async Task<Paiement?> SessionDemoAsync(string sessionId, string? utilisateurId, CancellationToken ct)
    {
        if (!ModeDemo || string.IsNullOrEmpty(sessionId) || !sessionId.StartsWith(PrefixeDemo + "cs_", StringComparison.Ordinal) || sessionId.Length > 60)
            return null;
        var p = await _db.Paiements.Include(x => x.Commande).ThenInclude(c => c!.Lignes)
            .FirstOrDefaultAsync(x => x.StripeSessionId == sessionId, ct);
        // La page n'est accessible qu'au propriétaire de la commande.
        return p?.Commande is not null && p.Commande.UtilisateurId == utilisateurId ? p : null;
    }

    public async Task<ResultatDemo> PayerDemoAsync(string sessionId, string? utilisateurId, string numero, string expiration, string cvc, CancellationToken ct = default)
    {
        var p = await SessionDemoAsync(sessionId, utilisateurId, ct);
        if (p is null) return new(EtapeDemo.Erreur, "Session de paiement introuvable.");
        var c = p.Commande!;
        if (c.Statut != StatutCommande.AttentePaiement) return new(EtapeDemo.Erreur, "Cette commande n'attend plus de paiement.", c.Id);

        var chiffres = new string((numero ?? "").Where(char.IsDigit).ToArray());
        if (!CartesTest.TryGetValue(chiffres, out var carte))
            return new(EtapeDemo.Refusee, "Banque de démonstration : seules les cartes de test indiquées sur la page sont acceptées. N'utilisez jamais une vraie carte.", c.Id);
        if (!ExpirationValide(expiration)) return new(EtapeDemo.Refusee, "Date d'expiration invalide ou dépassée (format MM/AA).", c.Id);
        if (cvc is null || cvc.Length is < 3 or > 4 || !cvc.All(char.IsDigit)) return new(EtapeDemo.Refusee, "Cryptogramme (CVC) invalide.", c.Id);

        var fin = chiffres[^4..];
        switch (carte.Issue)
        {
            case "refus":
                Journaliser(p, TypeTransaction.PaiementEchoue, c.Total, sessionId, null, "client", $"{carte.Marque} •••• {fin} : carte refusée par la banque");
                await _db.SaveChangesAsync(ct);
                return new(EtapeDemo.Refusee, "Paiement refusé par votre banque. Essayez une autre carte.", c.Id);
            case "fonds":
                Journaliser(p, TypeTransaction.PaiementEchoue, c.Total, sessionId, null, "client", $"{carte.Marque} •••• {fin} : provision insuffisante");
                await _db.SaveChangesAsync(ct);
                return new(EtapeDemo.Refusee, "Provision insuffisante. Essayez une autre carte.", c.Id);
            case "3ds":
                // La « banque » demande une validation : on mémorise seulement la fin du numéro, le temps de l'étape.
                Journaliser(p, TypeTransaction.SessionCreee, c.Total, sessionId, null, "client", $"{carte.Marque} •••• {fin} : authentification 3-D Secure demandée");
                await _db.SaveChangesAsync(ct);
                return new(EtapeDemo.Authentification, null, c.Id);
            default:
                return await ConfirmerDemoAsync(p, $"{carte.Marque} •••• {fin}", ct);
        }
    }

    public async Task<ResultatDemo> AuthentifierDemoAsync(string sessionId, string? utilisateurId, bool approuve, CancellationToken ct = default)
    {
        var p = await SessionDemoAsync(sessionId, utilisateurId, ct);
        if (p is null) return new(EtapeDemo.Erreur, "Session de paiement introuvable.");
        var c = p.Commande!;
        if (c.Statut != StatutCommande.AttentePaiement) return new(EtapeDemo.Erreur, "Cette commande n'attend plus de paiement.", c.Id);
        // L'étape 3-D Secure n'est valable que si elle a bien été demandée pour cette session.
        var demandee = await _db.TransactionsPaiement.Where(t => t.PaiementId == p.Id).OrderByDescending(t => t.Id)
            .Select(t => t.Detail).FirstOrDefaultAsync(ct);
        if (demandee is null || !demandee.Contains("3-D Secure demandée")) return new(EtapeDemo.Erreur, "Aucune authentification en attente.", c.Id);
        var carte = demandee.Split(" : ")[0];
        if (!approuve)
        {
            Journaliser(p, TypeTransaction.PaiementEchoue, c.Total, sessionId, null, "client", $"{carte} : authentification refusée par le titulaire");
            await _db.SaveChangesAsync(ct);
            return new(EtapeDemo.Refusee, "Authentification refusée : aucun montant n'a été débité.", c.Id);
        }
        return await ConfirmerDemoAsync(p, carte + " (3-D Secure)", ct);
    }

    private async Task<ResultatDemo> ConfirmerDemoAsync(Paiement p, string carte, CancellationToken ct)
    {
        var c = p.Commande!;
        // Même transition atomique que pour Stripe : une seule confirmation possible.
        var confirmee = await _db.Commandes.Where(x => x.Id == c.Id && x.Statut == StatutCommande.AttentePaiement)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.Statut, StatutCommande.Confirmee), ct);
        if (confirmee != 1) return new(EtapeDemo.Erreur, "Cette commande n'attend plus de paiement.", c.Id);
        c.Statut = StatutCommande.Confirmee;
        p.Statut = StatutPaiement.Accepte;
        p.Date = DateTime.UtcNow;
        p.StripePaymentIntentId = IdDemo("pi");
        Journaliser(p, TypeTransaction.PaiementReussi, c.Total, p.StripePaymentIntentId, null, "client", $"{carte} acceptée (banque de démonstration)");
        await _db.SaveChangesAsync(ct);
        _log.LogInformation("Commande {Numero} payée (banque de démonstration).", c.Numero);
        return new(EtapeDemo.Payee, null, c.Id);
    }

    private static bool ExpirationValide(string? exp)
    {
        var m = System.Text.RegularExpressions.Regex.Match(exp ?? "", @"^\s*(\d{2})\s*/\s*(\d{2})\s*$");
        if (!m.Success) return false;
        int mois = int.Parse(m.Groups[1].Value), an = 2000 + int.Parse(m.Groups[2].Value);
        if (mois is < 1 or > 12) return false;
        var fin = new DateTime(an, mois, 1).AddMonths(1);
        return fin > DateTime.UtcNow && an < DateTime.UtcNow.Year + 20;
    }

    private void Journaliser(Paiement p, TypeTransaction type, decimal montant, string? refStripe, string? evenementId, string origine, string? detail) =>
        _db.TransactionsPaiement.Add(new TransactionPaiement
        {
            Paiement = p, Type = type, Montant = montant, Devise = "MAD",
            ReferenceStripe = refStripe, EvenementStripeId = evenementId, Origine = origine,
            Detail = detail?.Length > 200 ? detail[..200] : detail
        });
}

/// <summary>Toutes les 5 minutes : libère le stock des commandes jamais payées et rattrape un webhook manqué.</summary>
public sealed class ReconciliationPaiementsService : BackgroundService
{
    private readonly IServiceProvider _services;
    private readonly ILogger<ReconciliationPaiementsService> _log;

    public ReconciliationPaiementsService(IServiceProvider services, ILogger<ReconciliationPaiementsService> log)
    {
        _services = services; _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var minuterie = new PeriodicTimer(TimeSpan.FromMinutes(5));
        do
        {
            try
            {
                using var scope = _services.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IPaiementStripeService>().ReconcilierAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _log.LogError(ex, "Contrôle des paiements en attente impossible.");
            }
        } while (await minuterie.WaitForNextTickAsync(stoppingToken));
    }
}
