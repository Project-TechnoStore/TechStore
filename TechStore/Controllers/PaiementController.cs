using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TechStore.Data;
using TechStore.Models;
using TechStore.Services;

namespace TechStore.Controllers;

/// <summary>
/// Paiement par carte via Stripe Checkout. Le numéro de carte est saisi sur la page hébergée par Stripe :
/// il ne transite jamais par TechStore. La commande n'est confirmée qu'après vérification auprès de Stripe.
/// </summary>
[Route("paiement")]
public class PaiementController : Controller
{
    private const int TailleMaxWebhook = 64 * 1024;
    private readonly IPaiementStripeService _stripe;
    private readonly TechStoreDbContext _db;
    private readonly ILogger<PaiementController> _log;

    public PaiementController(IPaiementStripeService stripe, TechStoreDbContext db, ILogger<PaiementController> log)
    {
        _stripe = stripe; _db = db; _log = log;
    }

    private string? UtilisateurId => User.FindFirstValue(ClaimTypes.NameIdentifier);

    /// <summary>Retour depuis Stripe après paiement : la session est relue chez Stripe (le paramètre d'URL seul ne prouve rien).</summary>
    [Authorize, HttpGet("succes")]
    public async Task<IActionResult> Succes([FromQuery(Name = "session_id")] string? sessionId)
    {
        var c = await _stripe.VerifierSessionAsync(sessionId ?? "", UtilisateurId, HttpContext.RequestAborted);
        if (c is null) return NotFound();
        if (c.Statut == StatutCommande.AttentePaiement)
            TempData["Info"] = "Paiement en cours de confirmation par la banque. Cette page se mettra à jour d'elle-même.";
        return c.Statut == StatutCommande.Confirmee
            ? RedirectToAction("Confirmation", "Commande", new { id = c.Id })
            : RedirectToAction("Details", "Commande", new { id = c.Id, verif = c.Statut == StatutCommande.AttentePaiement ? 1 : (int?)null });
    }

    /// <summary>Le client a quitté la page Stripe sans payer : le stock reste réservé jusqu'à l'expiration.</summary>
    [Authorize, HttpGet("annule/{id:int}")]
    public async Task<IActionResult> Annule(int id)
    {
        var c = await _db.Commandes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.UtilisateurId == UtilisateurId);
        if (c is null) return NotFound();
        if (c.Statut == StatutCommande.AttentePaiement)
            TempData["Erreur"] = "Paiement non effectué. Vous pouvez reprendre le paiement ou annuler la commande ; sans paiement, elle sera annulée automatiquement.";
        return RedirectToAction("Details", "Commande", new { id });
    }

    /// <summary>Reprendre le paiement d'une commande en attente (même page Stripe tant qu'elle est valide).</summary>
    [Authorize, HttpPost("reprendre/{id:int}")]
    public async Task<IActionResult> Reprendre(int id)
    {
        var proprietaire = await _db.Commandes.AnyAsync(x => x.Id == id && x.UtilisateurId == UtilisateurId);
        if (!proprietaire) return NotFound();
        var (ok, url, erreur) = await _stripe.CreerSessionAsync(id, "client", HttpContext.RequestAborted);
        if (!ok || url is null)
        {
            TempData["Erreur"] = erreur;
            return RedirectToAction("Details", "Commande", new { id });
        }
        return RedirectStripe(url);
    }

    /// <summary>
    /// Notifications Stripe. Pas de jeton anti-CSRF (appel serveur à serveur) : l'authenticité est
    /// garantie par la signature HMAC de l'en-tête Stripe-Signature, vérifiée avant tout traitement.
    /// </summary>
    [AllowAnonymous, IgnoreAntiforgeryToken, HttpPost("webhook"), RequestSizeLimit(TailleMaxWebhook)]
    public async Task<IActionResult> Webhook()
    {
        string json;
        using (var lecteur = new StreamReader(Request.Body))
            json = await lecteur.ReadToEndAsync(HttpContext.RequestAborted);
        if (json.Length > TailleMaxWebhook) return StatusCode(StatusCodes.Status413PayloadTooLarge, "trop volumineux");

        var ok = await _stripe.TraiterWebhookAsync(json, Request.Headers["Stripe-Signature"], HttpContext.RequestAborted);
        return ok ? Content("ok") : StatusCode(StatusCodes.Status400BadRequest, "signature invalide");
    }

    // ───────────── Banque de démonstration (développement, sans clé Stripe) ─────────────

    private async Task<Paiement?> PaiementDemoAsync(string sessionId) =>
        !_stripe.ModeDemo || !sessionId.StartsWith("demo_cs_", StringComparison.Ordinal) ? null
        : await _db.Paiements.AsNoTracking().Include(p => p.Commande).ThenInclude(c => c!.Lignes)
            .FirstOrDefaultAsync(p => p.StripeSessionId == sessionId && p.Commande!.UtilisateurId == UtilisateurId);

    [Authorize, HttpGet("demo/{sessionId}")]
    public async Task<IActionResult> Demo(string sessionId)
    {
        var p = await PaiementDemoAsync(sessionId);
        if (p is null) return NotFound();
        if (p.Commande!.Statut != StatutCommande.AttentePaiement) return RedirectToAction("Details", "Commande", new { id = p.CommandeId });
        ViewBag.SessionId = sessionId;
        return View(p.Commande);
    }

    [Authorize, HttpPost("demo/{sessionId}"), Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("auth")]
    public async Task<IActionResult> Demo(string sessionId, string? numero, string? expiration, string? cvc)
    {
        var r = await _stripe.PayerDemoAsync(sessionId, UtilisateurId, numero ?? "", expiration ?? "", cvc ?? "", HttpContext.RequestAborted);
        return SuiteDemo(sessionId, r);
    }

    [Authorize, HttpGet("demo/{sessionId}/3ds")]
    public async Task<IActionResult> Demo3ds(string sessionId)
    {
        var p = await PaiementDemoAsync(sessionId);
        if (p is null) return NotFound();
        if (p.Commande!.Statut != StatutCommande.AttentePaiement) return RedirectToAction("Details", "Commande", new { id = p.CommandeId });
        ViewBag.SessionId = sessionId;
        return View(p.Commande);
    }

    [Authorize, HttpPost("demo/{sessionId}/3ds")]
    public async Task<IActionResult> Demo3ds(string sessionId, bool approuve)
    {
        var r = await _stripe.AuthentifierDemoAsync(sessionId, UtilisateurId, approuve, HttpContext.RequestAborted);
        return SuiteDemo(sessionId, r);
    }

    private IActionResult SuiteDemo(string sessionId, ResultatDemo r)
    {
        switch (r.Etape)
        {
            case EtapeDemo.Payee:
                TempData["Succes"] = "Paiement accepté : votre commande est confirmée.";
                return RedirectToAction("Confirmation", "Commande", new { id = r.CommandeId });
            case EtapeDemo.Authentification:
                return RedirectToAction(nameof(Demo3ds), new { sessionId });
            case EtapeDemo.Refusee:
                TempData["Erreur"] = r.Message;
                return RedirectToAction(nameof(Demo), new { sessionId });
            default:
                if (r.CommandeId is null) return NotFound();
                TempData["Erreur"] = r.Message;
                return RedirectToAction("Details", "Commande", new { id = r.CommandeId });
        }
    }

    /// <summary>Redirection vers Stripe ou vers la page interne de la banque de démonstration (jamais vers une adresse arbitraire).</summary>
    internal static IActionResult RedirectStripe(string url)
    {
        if (url.StartsWith("/paiement/demo/demo_cs_", StringComparison.Ordinal) && !url.Contains("//") && !url.Contains('\\'))
            return new LocalRedirectResult(url);
        return Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && u.Host == "checkout.stripe.com"
            ? new RedirectResult(url, permanent: false, preserveMethod: false)
            : new BadRequestResult();
    }
}
