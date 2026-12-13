using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using TechStore.Data;
using TechStore.Models;
using TechStore.Services;

namespace TechStore.Controllers;

public class ContactViewModel
{
    [Required(ErrorMessage = "Indiquez votre nom."), StringLength(120), Display(Name = "Nom")]
    public string Nom { get; set; } = string.Empty;

    [Required(ErrorMessage = "Indiquez votre e-mail pour recevoir la réponse."), EmailAddress(ErrorMessage = "Adresse e-mail invalide."), StringLength(256), Display(Name = "E-mail")]
    public string Email { get; set; } = string.Empty;

    [Display(Name = "Sujet")]
    public SujetContact Sujet { get; set; } = SujetContact.Commande;

    [Display(Name = "Commande concernée (facultatif)")]
    public int? CommandeId { get; set; }

    [Required(ErrorMessage = "Écrivez votre message."), StringLength(2000, MinimumLength = 10, ErrorMessage = "Votre message doit faire entre 10 et 2 000 caractères."), Display(Name = "Message")]
    public string Texte { get; set; } = string.Empty;

    /// <summary>Champ piège invisible : rempli seulement par les robots.</summary>
    public string? SiteWeb { get; set; }

    [BindNever] public List<SelectListItem> Commandes { get; set; } = new();
    [BindNever] public List<MessageContact> MesMessages { get; set; } = new();
    [BindNever] public bool Connecte { get; set; }
}

/// <summary>Page Contact : ouverte à tous ; un client connecté retrouve ses messages et les réponses.</summary>
[AllowAnonymous]
public class ContactController : Controller
{
    public const string Adresse = "contact@techstore.ma";
    private readonly TechStoreDbContext _db;
    private readonly IFileNotifications _notifs;
    private readonly IEnvoiEmail _email;

    public ContactController(TechStoreDbContext db, IFileNotifications notifs, IEnvoiEmail email)
    {
        _db = db; _notifs = notifs; _email = email;
    }

    private string? Moi => User.FindFirstValue(ClaimTypes.NameIdentifier);

    [HttpGet("contact")]
    public async Task<IActionResult> Index(SujetContact? sujet, int? commande)
    {
        var vm = new ContactViewModel { Sujet = sujet ?? SujetContact.Commande, CommandeId = commande };
        if (Moi is { } id && await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id) is { } u)
        {
            vm.Nom = u.NomComplet;
            vm.Email = u.Email ?? "";
        }
        return View(await CompleterAsync(vm));
    }

    [HttpPost("contact"), EnableRateLimiting("auth")]
    public async Task<IActionResult> Index(ContactViewModel vm)
    {
        if (!string.IsNullOrEmpty(vm.SiteWeb)) return RedirectToAction(nameof(Index));   // robot : ignoré sans le lui dire

        Utilisateur? u = Moi is { } id ? await _db.Users.FirstOrDefaultAsync(x => x.Id == id) : null;
        if (u is not null) { vm.Email = u.Email ?? vm.Email; ModelState.Remove(nameof(vm.Email)); }
        if (vm.CommandeId is { } cid && (u is null || !await _db.Commandes.AnyAsync(c => c.Id == cid && c.UtilisateurId == u.Id)))
            vm.CommandeId = null;   // une commande ne peut être rattachée que par son propriétaire
        if (!ModelState.IsValid) return View(await CompleterAsync(vm));

        var m = new MessageContact
        {
            UtilisateurId = u?.Id, Nom = vm.Nom.Trim(), Email = vm.Email.Trim().ToLowerInvariant(),
            Sujet = vm.Sujet, CommandeId = vm.CommandeId, Texte = vm.Texte.Trim()
        };
        _db.MessagesContact.Add(m);
        await _db.SaveChangesAsync();
        _notifs.Publier(new EvtMessageContact(m.Id));
        await _email.EnvoyerAsync(m.Email, "TechStore : nous avons bien reçu votre message",
            $"Bonjour {m.Nom},\nNous avons bien reçu votre message ({m.Sujet.Libelle()}) et vous répondrons sous 48 h ouvrées" +
            (m.Sujet == SujetContact.Donnees ? " (30 jours au maximum pour une demande sur vos données)" : "") + ".\nL'équipe TechStore");

        TempData["Succes"] = "Message envoyé. Nous vous répondons sous 48 h ouvrées" + (u is null ? " par e-mail." : " : la réponse arrivera dans vos notifications et par e-mail.");
        return u is null ? RedirectToAction(nameof(Index)) : Redirect("/contact#mes-messages");
    }

    private async Task<ContactViewModel> CompleterAsync(ContactViewModel vm)
    {
        vm.Connecte = Moi is not null;
        if (Moi is { } id)
        {
            vm.Commandes = (await _db.Commandes.AsNoTracking().Where(c => c.UtilisateurId == id).OrderByDescending(c => c.Date).Take(20)
                    .Select(c => new { c.Id, c.Numero, c.Date, c.Total }).ToListAsync())
                .Select(c => new SelectListItem($"{c.Numero} · {c.Date.ToLocalTime():dd/MM/yyyy} · {c.Total.Mad()}", c.Id.ToString(), c.Id == vm.CommandeId)).ToList();
            vm.MesMessages = await _db.MessagesContact.AsNoTracking().Include(m => m.Commande).Where(m => m.UtilisateurId == id)
                .OrderByDescending(m => m.Date).Take(20).ToListAsync();
        }
        return vm;
    }
}

/// <summary>Messages reçus depuis la page Contact : lecture, suivi, réponse (e-mail + notification au client).</summary>
[Authorize(Roles = Roles.Administrateur)]
public class AdminMessagesController : Controller
{
    private readonly TechStoreDbContext _db;
    private readonly IFileNotifications _notifs;
    private readonly IEnvoiEmail _email;
    private readonly IJournalService _journal;

    public AdminMessagesController(TechStoreDbContext db, IFileNotifications notifs, IEnvoiEmail email, IJournalService journal)
    {
        _db = db; _notifs = notifs; _email = email; _journal = journal;
    }

    public async Task<IActionResult> Index(string filtre = "ouverts", SujetContact? sujet = null)
    {
        var q = _db.MessagesContact.AsNoTracking().Include(m => m.Commande).AsQueryable();
        q = filtre switch
        {
            "traites" => q.Where(m => m.Statut == StatutMessage.Traite),
            "tous" => q,
            _ => q.Where(m => m.Statut != StatutMessage.Traite)
        };
        if (sujet is not null) q = q.Where(m => m.Sujet == sujet);
        ViewBag.Filtre = filtre;
        ViewBag.Sujet = sujet;
        ViewBag.Nouveaux = await _db.MessagesContact.CountAsync(m => m.Statut == StatutMessage.Nouveau);
        return View(await q.OrderBy(m => m.Statut == StatutMessage.Traite).ThenByDescending(m => m.Date).Take(200).ToListAsync());
    }

    public async Task<IActionResult> Details(int id)
    {
        var m = await _db.MessagesContact.Include(x => x.Commande).Include(x => x.Utilisateur).FirstOrDefaultAsync(x => x.Id == id);
        if (m is null) return NotFound();
        if (m.Statut == StatutMessage.Nouveau) { m.Statut = StatutMessage.EnCours; await _db.SaveChangesAsync(); }   // ouvert = pris en charge
        ViewBag.Precedents = m.UtilisateurId is null
            ? await _db.MessagesContact.AsNoTracking().CountAsync(x => x.Email == m.Email && x.Id != id)
            : await _db.MessagesContact.AsNoTracking().CountAsync(x => x.UtilisateurId == m.UtilisateurId && x.Id != id);
        return View(m);
    }

    [HttpPost]
    public async Task<IActionResult> Repondre(int id, string? reponse)
    {
        var m = await _db.MessagesContact.FirstOrDefaultAsync(x => x.Id == id);
        if (m is null) return NotFound();
        reponse = reponse?.Trim();
        if (string.IsNullOrEmpty(reponse) || reponse.Length < 5) { TempData["Erreur"] = "Écrivez une réponse."; return RedirectToAction(nameof(Details), new { id }); }
        if (reponse.Length > 4000) reponse = reponse[..4000];

        m.Reponse = reponse;
        m.DateReponse = DateTime.UtcNow;
        m.ReponduPar = User.Identity?.Name;
        m.Statut = StatutMessage.Traite;
        await _db.SaveChangesAsync();

        var envoye = await _email.EnvoyerAsync(m.Email, $"TechStore : réponse à votre message ({m.Sujet.Libelle()})",
            $"Bonjour {m.Nom},\n\n{reponse}\n\n— Votre message du {m.Date.ToLocalTime():dd/MM/yyyy} —\n{m.Texte}\n\nL'équipe TechStore");
        if (m.UtilisateurId is not null) _notifs.Publier(new EvtReponseContact(m.Id));
        await _journal.AjouterAsync("Réponse à un message", $"{m.Nom} <{m.Email}>", m.Sujet.Libelle());
        TempData["Succes"] = "Réponse envoyée" + (m.UtilisateurId is null ? " par e-mail." : " par e-mail et dans les notifications du client.")
            + (envoye ? "" : " (L'e-mail n'a pas pu partir : vérifiez la configuration SMTP.)");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Statut(int id, StatutMessage statut)
    {
        var m = await _db.MessagesContact.FirstOrDefaultAsync(x => x.Id == id);
        if (m is null) return NotFound();
        m.Statut = statut;
        await _db.SaveChangesAsync();
        TempData["Succes"] = $"Message marqué « {statut.Libelle()} ».";
        return RedirectToAction(statut == StatutMessage.Traite ? nameof(Index) : nameof(Details), statut == StatutMessage.Traite ? null : new { id });
    }
}
