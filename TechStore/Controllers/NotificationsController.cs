using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using TechStore.Data;
using TechStore.Models;
using TechStore.Services;

namespace TechStore.Controllers;

public class NotificationsPageViewModel
{
    public List<Notification> Notifications { get; set; } = new();
    public CategorieNotification? Categorie { get; set; }
    public int Page { get; set; }
    public int Pages { get; set; }
    public int NonLues { get; set; }
    public bool EstAdmin { get; set; }
    public Utilisateur Utilisateur { get; set; } = null!;
    public List<AlerteProduit> Alertes { get; set; } = new();
}

/// <summary>Cloche, page des notifications, préférences, produits suivis ; nouveautés pour tous.</summary>
public class NotificationsController : Controller
{
    public const int ParPage = 25;
    private readonly TechStoreDbContext _db;
    public NotificationsController(TechStoreDbContext db) => _db = db;

    private string Moi => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    /// <summary>Visiteurs compris : produits mis en ligne depuis la dernière visite (date gardée dans le navigateur, jamais côté serveur).</summary>
    [HttpGet, AllowAnonymous, ResponseCache(Duration = 30, Location = ResponseCacheLocation.Client)]
    public async Task<IActionResult> Nouveautes(long? depuis)
    {
        var plancher = DateTime.UtcNow.AddDays(-30);
        var q = _db.Produits.AsNoTracking().Where(p => p.Actif && p.DatePublication != null && p.DatePublication > plancher);
        var total = 0;
        if (depuis is > 0)
        {
            var d = DateTimeOffset.FromUnixTimeMilliseconds(Math.Min(depuis.Value, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())).UtcDateTime;
            total = await q.CountAsync(p => p.DatePublication > d);
        }
        var liste = await q.OrderByDescending(p => p.DatePublication).Take(6).ToListAsync();
        return Json(new { nouveaux = total, items = liste.Select(NotificationsWorker.VersNouveaute) });
    }

    /// <summary>Contenu de la cloche pour un utilisateur connecté.</summary>
    [HttpGet, Authorize]
    public async Task<IActionResult> Panneau()
    {
        var items = await _db.Notifications.AsNoTracking().Where(n => n.UtilisateurId == Moi).OrderByDescending(n => n.Date).Take(8).ToListAsync();
        var nonLues = await _db.Notifications.CountAsync(n => n.UtilisateurId == Moi && !n.Lue);
        var nouveautes = await _db.Users.Where(u => u.Id == Moi).Select(u => u.NotifNouveautes).FirstOrDefaultAsync();
        Response.Headers.CacheControl = "no-store";
        return Json(new { nonLues, nouveautes, items = items.Select(NotificationDto.De) });
    }

    [HttpGet, Authorize]
    public async Task<IActionResult> Index(CategorieNotification? categorie, int page = 1)
    {
        var estAdmin = User.IsInRole(Roles.Administrateur);
        var q = _db.Notifications.AsNoTracking().Where(n => n.UtilisateurId == Moi);
        if (categorie is not null) q = q.Where(n => n.Categorie == categorie);
        var total = await q.CountAsync();
        var pages = Math.Max(1, (total + ParPage - 1) / ParPage);
        page = Math.Clamp(page, 1, pages);
        return View(new NotificationsPageViewModel
        {
            Notifications = await q.OrderByDescending(n => n.Date).Skip((page - 1) * ParPage).Take(ParPage).ToListAsync(),
            Categorie = categorie, Page = page, Pages = pages, EstAdmin = estAdmin,
            NonLues = await _db.Notifications.CountAsync(n => n.UtilisateurId == Moi && !n.Lue),
            Utilisateur = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == Moi),
            Alertes = estAdmin ? new() : await _db.AlertesProduit.AsNoTracking().Include(a => a.Produit)
                .Where(a => a.UtilisateurId == Moi).OrderBy(a => a.DateDeclenchement != null).ThenByDescending(a => a.Date).Take(50).ToListAsync()
        });
    }

    /// <summary>Ouvre la notification : la marque comme lue puis suit son lien (toujours local).</summary>
    [HttpGet, Authorize]
    public async Task<IActionResult> Ouvrir(long id)
    {
        var n = await _db.Notifications.FirstOrDefaultAsync(x => x.Id == id && x.UtilisateurId == Moi);
        if (n is null) return RedirectToAction(nameof(Index));
        if (!n.Lue) { n.Lue = true; await _db.SaveChangesAsync(); }
        return n.Lien is not null && Url.IsLocalUrl(n.Lien) ? LocalRedirect(n.Lien) : RedirectToAction(nameof(Index));
    }

    [HttpPost, Authorize]
    public async Task<IActionResult> ToutLire()
    {
        var nb = await _db.Notifications.Where(n => n.UtilisateurId == Moi && !n.Lue).ExecuteUpdateAsync(s => s.SetProperty(n => n.Lue, true));
        if (Request.Headers.XRequestedWith == "fetch") return Json(new { ok = true, nb });
        TempData["Succes"] = nb == 0 ? "Aucune notification non lue." : $"{nb} notification(s) marquée(s) comme lue(s).";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, Authorize]
    public async Task<IActionResult> Supprimer(long id)
    {
        await _db.Notifications.Where(n => n.Id == id && n.UtilisateurId == Moi).ExecuteDeleteAsync();
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Préférences du client. L'avancement des commandes n'est pas désactivable : c'est une information sur un achat en cours.</summary>
    [HttpPost, Authorize]
    public async Task<IActionResult> Preferences(bool promotions, bool alertes, bool nouveautes)
    {
        await _db.Users.Where(u => u.Id == Moi).ExecuteUpdateAsync(s => s
            .SetProperty(u => u.NotifPromotions, promotions)
            .SetProperty(u => u.NotifAlertes, alertes)
            .SetProperty(u => u.NotifNouveautes, nouveautes));
        TempData["Succes"] = "Préférences de notification enregistrées.";
        return RedirectToAction(nameof(Index), null, "preferences");
    }

    /// <summary>Suivre (ou ne plus suivre) un produit : retour en stock ou baisse de prix.</summary>
    [HttpPost, Authorize(Roles = Roles.Client)]
    public async Task<IActionResult> Alerte(int produitId, TypeAlerte type, string? returnUrl)
    {
        IActionResult Retour() => Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : Redirect($"/catalogue/{produitId}");
        var p = await _db.Produits.FirstOrDefaultAsync(x => x.Id == produitId && x.Actif);
        if (p is null) return NotFound();
        var existante = await _db.AlertesProduit.FirstOrDefaultAsync(a => a.UtilisateurId == Moi && a.ProduitId == produitId && a.Type == type);
        if (existante is not null && existante.DateDeclenchement is null)
        {
            _db.AlertesProduit.Remove(existante);
            await _db.SaveChangesAsync();
            TempData["Info"] = type == TypeAlerte.RetourStock ? "Vous ne serez plus prévenu du retour en stock." : "Vous ne suivez plus le prix de ce produit.";
            return Retour();
        }
        if (type == TypeAlerte.RetourStock && p.Stock > 0) { TempData["Info"] = "Ce produit est déjà en stock."; return Retour(); }
        if (await _db.AlertesProduit.CountAsync(a => a.UtilisateurId == Moi && a.DateDeclenchement == null) >= 50)
        { TempData["Erreur"] = "50 produits suivis au maximum. Retirez-en depuis vos notifications."; return Retour(); }

        if (existante is null) { existante = new AlerteProduit { UtilisateurId = Moi, ProduitId = produitId, Type = type }; _db.AlertesProduit.Add(existante); }
        existante.Date = DateTime.UtcNow;
        existante.DateDeclenchement = null;
        existante.PrixReference = type == TypeAlerte.BaissePrix ? p.PrixActuel : null;
        await _db.SaveChangesAsync();
        var actives = await _db.Users.Where(u => u.Id == Moi).Select(u => u.NotifAlertes).FirstAsync();
        TempData["Succes"] = (type == TypeAlerte.RetourStock ? "C'est noté : vous serez prévenu dès son retour en stock." : $"Prix suivi : vous serez prévenu s'il passe sous {p.PrixActuel.Mad()}.")
            + (actives ? "" : " (Activez « Alertes produits » dans vos préférences pour recevoir l'alerte.)");
        return Retour();
    }

    [HttpPost, Authorize]
    public async Task<IActionResult> RetirerAlerte(int id)
    {
        await _db.AlertesProduit.Where(a => a.Id == id && a.UtilisateurId == Moi).ExecuteDeleteAsync();
        TempData["Succes"] = "Produit retiré de vos suivis.";
        return RedirectToAction(nameof(Index), null, "suivis");
    }
}

/// <summary>Lettre des nouveautés pour les visiteurs : consentement explicite, double confirmation, désinscription en un clic.</summary>
[AllowAnonymous]
public class NewsletterController : Controller
{
    private readonly TechStoreDbContext _db;
    private readonly IEnvoiEmail _email;
    public NewsletterController(TechStoreDbContext db, IEnvoiEmail email) { _db = db; _email = email; }

    public static string NouveauJeton() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();

    [HttpPost, EnableRateLimiting("auth")]
    public async Task<IActionResult> Inscription(string? email, bool consentement, string? returnUrl)
    {
        IActionResult Retour() => Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction("Index", "Home");
        email = email?.Trim().ToLowerInvariant();
        if (!consentement) { TempData["Erreur"] = "Cochez la case pour accepter de recevoir la lettre des nouveautés."; return Retour(); }
        if (string.IsNullOrEmpty(email) || email.Length > 256 || !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email))
        { TempData["Erreur"] = "Adresse e-mail invalide."; return Retour(); }

        var a = await _db.AbonnesNewsletter.FirstOrDefaultAsync(x => x.Email == email);
        if (a is null) { a = new AbonneNewsletter { Email = email, Jeton = NouveauJeton() }; _db.AbonnesNewsletter.Add(a); }
        if (!a.Confirme)
        {
            a.DateInscription = DateTime.UtcNow;
            await _db.SaveChangesAsync();
            var b = $"{Request.Scheme}://{Request.Host}";
            await _email.EnvoyerAsync(email, "TechStore : confirmez votre inscription",
                $"Confirmez votre inscription à la lettre des nouveautés TechStore : {b}/Newsletter/Confirmer?jeton={a.Jeton}\n" +
                $"Vous n'êtes pas à l'origine de cette demande ? Ignorez ce message, aucune lettre ne vous sera envoyée.");
        }
        // Même réponse dans tous les cas : on ne révèle pas si une adresse est déjà inscrite.
        TempData["Succes"] = "Merci ! Un e-mail de confirmation vient d'être envoyé : cliquez sur le lien pour valider votre inscription.";
        return Retour();
    }

    [HttpGet]
    public async Task<IActionResult> Confirmer(string? jeton)
    {
        var a = jeton is { Length: 48 } ? await _db.AbonnesNewsletter.FirstOrDefaultAsync(x => x.Jeton == jeton) : null;
        if (a is not null && !a.Confirme) { a.Confirme = true; a.DateConfirmation = DateTime.UtcNow; await _db.SaveChangesAsync(); }
        ViewBag.Ok = a is not null;
        ViewBag.Jeton = a?.Jeton;
        ViewBag.Mode = "confirmer";
        return View("Message");
    }

    /// <summary>Désinscription en un clic : l'adresse est supprimée, pas seulement désactivée.</summary>
    [HttpGet]
    public async Task<IActionResult> Desinscription(string? jeton)
    {
        var nb = jeton is { Length: 48 } ? await _db.AbonnesNewsletter.Where(x => x.Jeton == jeton).ExecuteDeleteAsync() : 0;
        ViewBag.Ok = nb > 0;
        ViewBag.Mode = "desinscription";
        return View("Message");
    }
}
