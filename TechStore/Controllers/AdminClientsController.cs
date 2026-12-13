using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TechStore.Data;
using TechStore.Models;
using TechStore.Services;

namespace TechStore.Controllers;

public record LigneClient(string Id, string NomComplet, string Email, string? Ville, DateTime DateInscription, int Commandes, decimal Depense, DateTime? DerniereCommande, bool Suspendu, bool Admin);

public class NouvelAdminViewModel
{
    [Required(ErrorMessage = "Le nom est obligatoire."), StringLength(120), Display(Name = "Nom complet")]
    public string NomComplet { get; set; } = string.Empty;

    [Required(ErrorMessage = "L'e-mail est obligatoire."), EmailAddress(ErrorMessage = "Adresse e-mail invalide."), StringLength(256), Display(Name = "E-mail")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Le mot de passe est obligatoire."), StringLength(100, MinimumLength = 10, ErrorMessage = "10 caractères au minimum pour un administrateur.")]
    [DataType(DataType.Password), Display(Name = "Mot de passe provisoire")]
    public string MotDePasse { get; set; } = string.Empty;

    [Compare(nameof(MotDePasse), ErrorMessage = "Les mots de passe ne correspondent pas."), DataType(DataType.Password), Display(Name = "Confirmer le mot de passe")]
    public string Confirmation { get; set; } = string.Empty;
}

/// <summary>Clients : fiche, historique, suspension ; création d'un autre administrateur.</summary>
[Authorize(Roles = Roles.Administrateur)]
public class AdminClientsController : Controller
{
    public const int ParPage = 30;
    private readonly TechStoreDbContext _db;
    private readonly UserManager<Utilisateur> _users;
    private readonly IJournalService _journal;
    private readonly IFileNotifications _notifs;

    public AdminClientsController(TechStoreDbContext db, UserManager<Utilisateur> users, IJournalService journal, IFileNotifications notifs)
    {
        _db = db; _users = users; _journal = journal; _notifs = notifs;
    }

    private string Moi => User.Identity?.Name ?? "un administrateur";

    private static bool EstSuspendu(Utilisateur u) => u.LockoutEnd > DateTimeOffset.UtcNow.AddYears(10);

    public async Task<IActionResult> Index(string? q, string filtre = "clients", int page = 1)
    {
        var adminIds = (await _users.GetUsersInRoleAsync(Roles.Administrateur)).Select(u => u.Id).ToHashSet();
        var requete = _db.Users.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var t = q.Trim();
            requete = requete.Where(u => u.NomComplet.Contains(t) || u.Email!.Contains(t) || (u.Ville != null && u.Ville.Contains(t)));
        }
        var seuil = DateTimeOffset.UtcNow.AddYears(10);
        requete = filtre switch
        {
            "admins" => requete.Where(u => adminIds.Contains(u.Id)),
            "suspendus" => requete.Where(u => u.LockoutEnd > seuil),
            _ => requete.Where(u => !adminIds.Contains(u.Id))
        };
        var total = await requete.CountAsync();
        var pages = Math.Max(1, (total + ParPage - 1) / ParPage);
        page = Math.Clamp(page, 1, pages);

        var lignes = await requete.OrderByDescending(u => u.DateInscription).Skip((page - 1) * ParPage).Take(ParPage)
            .Select(u => new
            {
                u.Id, u.NomComplet, u.Email, u.Ville, u.DateInscription, u.LockoutEnd,
                Commandes = u.Commandes.Count,
                Depense = u.Commandes.Where(c => c.Statut != StatutCommande.Annulee && c.Paiement!.Statut == StatutPaiement.Accepte).Sum(c => (decimal?)c.Total) ?? 0,
                Derniere = u.Commandes.Max(c => (DateTime?)c.Date)
            }).ToListAsync();

        ViewBag.Q = q;
        ViewBag.Filtre = filtre;
        ViewBag.Page = page;
        ViewBag.Pages = pages;
        ViewBag.Total = total;
        return View(lignes.Select(u => new LigneClient(u.Id, u.NomComplet, u.Email ?? "", u.Ville, u.DateInscription, u.Commandes, u.Depense, u.Derniere,
            u.LockoutEnd > seuil, adminIds.Contains(u.Id))).ToList());
    }

    public async Task<IActionResult> Details(string id)
    {
        var u = await _db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (u is null) return NotFound();
        ViewBag.Commandes = await _db.Commandes.AsNoTracking().Include(c => c.Paiement).Include(c => c.Lignes)
            .Where(c => c.UtilisateurId == id).OrderByDescending(c => c.Date).ToListAsync();
        ViewBag.Configurations = await _db.ConfigurationsPC.CountAsync(c => c.UtilisateurId == id);
        ViewBag.Suspendu = EstSuspendu(u);
        ViewBag.Admin = await _users.IsInRoleAsync(u, Roles.Administrateur);
        ViewBag.Moi = u.Id == _users.GetUserId(User);
        return View(u);
    }

    /// <summary>Suspend un compte client : connexion refusée, sessions ouvertes fermées en moins d'une minute.</summary>
    [HttpPost]
    public async Task<IActionResult> Suspendre(string id)
    {
        var u = await _users.FindByIdAsync(id);
        if (u is null) return NotFound();
        if (u.Id == _users.GetUserId(User) || await _users.IsInRoleAsync(u, Roles.Administrateur))
        {
            TempData["Erreur"] = "Un compte administrateur ne peut pas être suspendu depuis cette page.";
            return RedirectToAction(nameof(Details), new { id });
        }
        await _users.SetLockoutEnabledAsync(u, true);
        await _users.SetLockoutEndDateAsync(u, DateTimeOffset.MaxValue);
        await _users.UpdateSecurityStampAsync(u);
        await _journal.AjouterAsync("Compte suspendu", $"{u.NomComplet} <{u.Email}>");
        _notifs.Publier(new EvtCompte(u.Id, ActionCompte.Suspendu, Moi));
        TempData["Succes"] = $"Le compte de {u.NomComplet} est suspendu.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> Reactiver(string id)
    {
        var u = await _users.FindByIdAsync(id);
        if (u is null) return NotFound();
        await _users.SetLockoutEndDateAsync(u, null);
        await _users.ResetAccessFailedCountAsync(u);
        await _journal.AjouterAsync("Compte réactivé", $"{u.NomComplet} <{u.Email}>");
        _notifs.Publier(new EvtCompte(u.Id, ActionCompte.Reactive, Moi));
        TempData["Succes"] = $"Le compte de {u.NomComplet} est réactivé.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpGet]
    public IActionResult NouvelAdmin() => View(new NouvelAdminViewModel());

    /// <summary>Crée un administrateur. Le mot de passe provisoire est saisi par l'administrateur et transmis par lui.</summary>
    [HttpPost]
    public async Task<IActionResult> NouvelAdmin(NouvelAdminViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);
        var u = new Utilisateur { UserName = vm.Email.Trim(), Email = vm.Email.Trim(), NomComplet = vm.NomComplet.Trim(), EmailConfirmed = true };
        var r = await _users.CreateAsync(u, vm.MotDePasse);
        if (!r.Succeeded)
        {
            foreach (var e in r.Errors)
                ModelState.AddModelError(e.Code.Contains("Email") || e.Code.Contains("UserName") ? nameof(vm.Email) : nameof(vm.MotDePasse),
                    e.Code is "DuplicateUserName" or "DuplicateEmail" ? "Cette adresse e-mail est déjà utilisée." : e.Description);
            return View(vm);
        }
        await _users.AddToRoleAsync(u, Roles.Administrateur);
        await _journal.AjouterAsync("Administrateur créé", $"{u.NomComplet} <{u.Email}>");
        _notifs.Publier(new EvtCompte(u.Id, ActionCompte.AdminCree, Moi));
        TempData["Succes"] = $"Administrateur {u.NomComplet} créé. Transmettez-lui son mot de passe provisoire par un canal sûr ; il pourra activer la double authentification.";
        return RedirectToAction(nameof(Index), new { filtre = "admins" });
    }
}
