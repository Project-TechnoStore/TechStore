using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TechStore.Data;
using TechStore.Models;
using TechStore.Services;

namespace TechStore.Controllers;

// ───────────── Codes promo ─────────────

public class CodePromoFormViewModel : IValidatableObject
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Le code est obligatoire."), StringLength(30, MinimumLength = 3, ErrorMessage = "Entre 3 et 30 caractères.")]
    [RegularExpression(@"^[A-Za-z0-9\-]+$", ErrorMessage = "Lettres, chiffres et tirets uniquement.")]
    public string Code { get; set; } = string.Empty;

    [Display(Name = "Type de remise")] public TypeRemise Type { get; set; }

    [Range(0.01, 1_000_000, ErrorMessage = "La valeur doit être positive.")]
    [Display(Name = "Valeur")] public decimal Valeur { get; set; }

    [Range(0, 1_000_000)]
    [Display(Name = "Montant minimum du panier (MAD)")] public decimal MontantMinimum { get; set; }

    [DataType(DataType.Date), Display(Name = "Valable à partir du")] public DateTime? DateDebut { get; set; }
    [DataType(DataType.Date), Display(Name = "Valable jusqu'au (inclus)")] public DateTime? DateFin { get; set; }

    [Range(1, 1_000_000, ErrorMessage = "Au moins 1 utilisation.")]
    [Display(Name = "Nombre maximum d'utilisations")] public int? UtilisationsMax { get; set; }

    public bool Actif { get; set; } = true;
    public int Utilisations { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext _)
    {
        if (Type == TypeRemise.Pourcentage && (Valeur < 1 || Valeur > 90))
            yield return new("Un pourcentage doit être compris entre 1 et 90.", new[] { nameof(Valeur) });
        if (DateDebut is { } d && DateFin is { } f && f < d)
            yield return new("La date de fin doit suivre la date de début.", new[] { nameof(DateFin) });
    }
}

[Authorize(Roles = Roles.Administrateur)]
public class AdminCodesPromoController : Controller
{
    private readonly TechStoreDbContext _db;
    private readonly IJournalService _journal;
    public AdminCodesPromoController(TechStoreDbContext db, IJournalService journal) { _db = db; _journal = journal; }

    public async Task<IActionResult> Index()
    {
        ViewBag.Promos = await _db.Produits.AsNoTracking().Include(p => p.Categorie)
            .Where(p => p.PrixPromo != null).OrderBy(p => p.PromoFin).ToListAsync();
        return View(await _db.CodesPromo.AsNoTracking().OrderByDescending(c => c.Actif).ThenByDescending(c => c.DateCreation).ToListAsync());
    }

    [HttpGet] public IActionResult Create() => View("Form", new CodePromoFormViewModel());

    [HttpPost]
    public async Task<IActionResult> Create(CodePromoFormViewModel vm)
    {
        vm.Code = IPromoService.Normaliser(vm.Code);
        if (await _db.CodesPromo.AnyAsync(c => c.Code == vm.Code)) ModelState.AddModelError(nameof(vm.Code), "Ce code existe déjà.");
        if (!ModelState.IsValid) return View("Form", vm);
        var c = new CodePromo();
        Appliquer(vm, c);
        _db.CodesPromo.Add(c);
        await _db.SaveChangesAsync();
        await _journal.AjouterAsync("Code promo créé", c.Code, $"{c.Libelle}, minimum {c.MontantMinimum.Mad()}");
        TempData["Succes"] = $"Code {c.Code} créé.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var c = await _db.CodesPromo.FindAsync(id);
        if (c is null) return NotFound();
        return View("Form", new CodePromoFormViewModel
        {
            Id = c.Id, Code = c.Code, Type = c.Type, Valeur = c.Valeur, MontantMinimum = c.MontantMinimum,
            DateDebut = c.DateDebut?.ToLocalTime().Date, DateFin = c.DateFin?.ToLocalTime().Date.AddDays(-1),
            UtilisationsMax = c.UtilisationsMax, Actif = c.Actif, Utilisations = c.Utilisations
        });
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int id, CodePromoFormViewModel vm)
    {
        var c = await _db.CodesPromo.FindAsync(id);
        if (c is null) return NotFound();
        vm.Code = IPromoService.Normaliser(vm.Code);
        vm.Utilisations = c.Utilisations;
        if (await _db.CodesPromo.AnyAsync(x => x.Code == vm.Code && x.Id != id)) ModelState.AddModelError(nameof(vm.Code), "Ce code existe déjà.");
        if (vm.UtilisationsMax is { } m && m < c.Utilisations) ModelState.AddModelError(nameof(vm.UtilisationsMax), $"Déjà utilisé {c.Utilisations} fois.");
        if (!ModelState.IsValid) return View("Form", vm);
        Appliquer(vm, c);
        await _db.SaveChangesAsync();
        await _journal.AjouterAsync("Code promo modifié", c.Code, $"{c.Libelle}, {(c.Actif ? "actif" : "inactif")}");
        TempData["Succes"] = $"Code {c.Code} enregistré.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Basculer(int id)
    {
        var c = await _db.CodesPromo.FindAsync(id);
        if (c is null) return NotFound();
        c.Actif = !c.Actif;
        await _db.SaveChangesAsync();
        await _journal.AjouterAsync(c.Actif ? "Code promo activé" : "Code promo désactivé", c.Code);
        TempData["Succes"] = $"Code {c.Code} {(c.Actif ? "activé" : "désactivé")}.";
        return RedirectToAction(nameof(Index));
    }

    private static void Appliquer(CodePromoFormViewModel vm, CodePromo c)
    {
        c.Code = vm.Code;
        c.Type = vm.Type;
        c.Valeur = vm.Valeur;
        c.MontantMinimum = vm.MontantMinimum;
        // Dates saisies en heure locale ; la date de fin est incluse (fin = lendemain à minuit).
        c.DateDebut = vm.DateDebut is { } d ? DateTime.SpecifyKind(d.Date, DateTimeKind.Local).ToUniversalTime() : null;
        c.DateFin = vm.DateFin is { } f ? DateTime.SpecifyKind(f.Date.AddDays(1), DateTimeKind.Local).ToUniversalTime() : null;
        c.UtilisationsMax = vm.UtilisationsMax;
        c.Actif = vm.Actif;
    }
}

// ───────────── Journal d'activité ─────────────

[Authorize(Roles = Roles.Administrateur)]
public class AdminJournalController : Controller
{
    public const int ParPage = 50;
    private readonly TechStoreDbContext _db;
    public AdminJournalController(TechStoreDbContext db) => _db = db;

    // « type » et non « action » : « action » est aussi la valeur de route MVC (Index) et l'écraserait.
    public async Task<IActionResult> Index(string? q, string? type, int page = 1)
    {
        var action = type;
        var requete = _db.Journal.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(action)) requete = requete.Where(j => j.Action == action);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var t = q.Trim();
            requete = requete.Where(j => j.Auteur.Contains(t) || (j.Cible != null && j.Cible.Contains(t)) || (j.Detail != null && j.Detail.Contains(t)));
        }
        var total = await requete.CountAsync();
        page = Math.Clamp(page, 1, Math.Max(1, (total + ParPage - 1) / ParPage));
        ViewBag.Actions = await _db.Journal.Select(j => j.Action).Distinct().OrderBy(a => a).ToListAsync();
        ViewBag.Action = action;
        ViewBag.Q = q;
        ViewBag.Page = page;
        ViewBag.Pages = Math.Max(1, (total + ParPage - 1) / ParPage);
        ViewBag.Total = total;
        return View(await requete.OrderByDescending(j => j.Date).ThenByDescending(j => j.Id).Skip((page - 1) * ParPage).Take(ParPage).ToListAsync());
    }
}

// ───────────── Contenu de l'accueil ─────────────

[Authorize(Roles = Roles.Administrateur)]
public class AdminContenuController : Controller
{
    private readonly IContenuSite _contenu;
    private readonly IJournalService _journal;
    private readonly TechStoreDbContext _db;
    private readonly IEnvoiEmail _email;
    public const string CleDernierEnvoi = "newsletter.dernierEnvoi";

    public AdminContenuController(IContenuSite contenu, IJournalService journal, TechStoreDbContext db, IEnvoiEmail email)
    {
        _contenu = contenu; _journal = journal; _db = db; _email = email;
    }

    private async Task<DateTime> DernierEnvoiAsync()
    {
        var v = await _db.ParametresSite.Where(p => p.Cle == CleDernierEnvoi).Select(p => p.Valeur).FirstOrDefaultAsync();
        return DateTime.TryParse(v, null, System.Globalization.DateTimeStyles.RoundtripKind, out var d) ? d : DateTime.UtcNow.AddDays(-30);
    }

    private async Task<List<Produit>> NouveautesDepuisAsync(DateTime depuis) =>
        await _db.Produits.AsNoTracking().Where(p => p.Actif && p.DatePublication > depuis).OrderByDescending(p => p.DatePublication).Take(12).ToListAsync();

    public async Task<IActionResult> Index()
    {
        var depuis = await DernierEnvoiAsync();
        ViewBag.Abonnes = await _db.AbonnesNewsletter.CountAsync(a => a.Confirme);
        ViewBag.EnAttente = await _db.AbonnesNewsletter.CountAsync(a => !a.Confirme);
        ViewBag.DernierEnvoi = await _db.ParametresSite.AnyAsync(p => p.Cle == CleDernierEnvoi) ? depuis : (DateTime?)null;
        ViewBag.Nouveautes = await NouveautesDepuisAsync(depuis);
        ViewBag.EmailReel = !_email.ModeDeveloppement;
        return View(await _contenu.LireAsync());
    }

    /// <summary>Envoie la lettre des nouveautés aux abonnés confirmés (produits mis en ligne depuis le dernier envoi).</summary>
    [HttpPost]
    public async Task<IActionResult> EnvoyerLettre()
    {
        var produits = await NouveautesDepuisAsync(await DernierEnvoiAsync());
        if (produits.Count == 0) { TempData["Erreur"] = "Aucun nouveau produit depuis la dernière lettre."; return RedirectToAction(nameof(Index), null, "newsletter"); }
        var abonnes = await _db.AbonnesNewsletter.Where(a => a.Confirme).ToListAsync();
        if (abonnes.Count == 0) { TempData["Erreur"] = "Aucun abonné confirmé pour l'instant."; return RedirectToAction(nameof(Index), null, "newsletter"); }

        var b = $"{Request.Scheme}://{Request.Host}";
        var corps = string.Join("\n", produits.Select(p => $"• {p.Marque} {p.Nom} : {p.PrixActuel.Mad()}" + (p.EnPromo ? $" (au lieu de {p.Prix.Mad()})" : "") + $" : {b}/catalogue/{p.Id}"));
        var envoyes = 0;
        foreach (var a in abonnes)
        {
            if (await _email.EnvoyerAsync(a.Email, $"TechStore : {produits.Count} nouveauté(s)",
                    $"Nouveautés TechStore\n\n{corps}\n\nSe désinscrire en un clic : {b}/Newsletter/Desinscription?jeton={a.Jeton}"))
            { a.DernierEnvoi = DateTime.UtcNow; envoyes++; }
        }
        var param = await _db.ParametresSite.FindAsync(CleDernierEnvoi);
        if (param is null) _db.ParametresSite.Add(new ParametreSite { Cle = CleDernierEnvoi, Valeur = DateTime.UtcNow.ToString("O") });
        else param.Valeur = DateTime.UtcNow.ToString("O");
        await _db.SaveChangesAsync();
        await _journal.AjouterAsync("Lettre des nouveautés envoyée", $"{envoyes} abonné(s)", string.Join(", ", produits.Select(p => p.Reference)));
        TempData["Succes"] = $"Lettre envoyée à {envoyes} abonné(s) avec {produits.Count} nouveauté(s)." + (_email.ModeDeveloppement ? " (Développement : e-mails écrits dans le journal du serveur.)" : "");
        return RedirectToAction(nameof(Index), null, "newsletter");
    }

    [HttpPost]
    public async Task<IActionResult> Index(Dictionary<string, string> valeurs, bool reinitialiser = false)
    {
        var avant = await _contenu.LireAsync();
        if (reinitialiser) valeurs = ContenuSite.Champs.ToDictionary(c => c.Cle, c => c.Defaut);
        await _contenu.EnregistrerAsync(valeurs);
        var modifies = ContenuSite.Champs.Where(c => valeurs.TryGetValue(c.Cle, out var v) && (v ?? "").Trim() != avant[c.Cle]).Select(c => c.Libelle).ToList();
        await _journal.AjouterAsync(reinitialiser ? "Accueil réinitialisé" : "Accueil modifié", "Haut de page", modifies.Count == 0 ? "Aucun changement" : string.Join(", ", modifies));
        TempData["Succes"] = reinitialiser ? "Textes d'origine rétablis." : "Textes de l'accueil enregistrés.";
        return RedirectToAction(nameof(Index));
    }
}

// ───────────── Sécurité : double authentification par e-mail ─────────────

[Authorize(Roles = Roles.Administrateur)]
public class AdminSecuriteController : Controller
{
    private readonly UserManager<Utilisateur> _users;
    private readonly SignInManager<Utilisateur> _signIn;
    private readonly IEnvoiEmail _email;
    private readonly IJournalService _journal;

    public AdminSecuriteController(UserManager<Utilisateur> users, SignInManager<Utilisateur> signIn, IEnvoiEmail email, IJournalService journal)
    {
        _users = users; _signIn = signIn; _email = email; _journal = journal;
    }

    public async Task<IActionResult> Index()
    {
        var u = await _users.GetUserAsync(User);
        if (u is null) return Challenge();
        ViewBag.Active = u.TwoFactorEnabled;
        ViewBag.Email = u.Email;
        ViewBag.EmailDisponible = _email.Disponible;
        ViewBag.ModeDev = _email.ModeDeveloppement;
        ViewBag.CodeEnvoye = TempData["CodeEnvoye"] is true;
        return View();
    }

    /// <summary>Étape 1 : envoie un code pour prouver que l'adresse reçoit bien les e-mails.</summary>
    [HttpPost, Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("auth")]
    public async Task<IActionResult> EnvoyerCode()
    {
        var u = await _users.GetUserAsync(User);
        if (u is null) return Challenge();
        if (!_email.Disponible) { TempData["Erreur"] = "Aucun serveur d'envoi d'e-mails n'est configuré."; return RedirectToAction(nameof(Index)); }
        var code = await _users.GenerateTwoFactorTokenAsync(u, TokenOptions.DefaultEmailProvider);
        var ok = await _email.EnvoyerAsync(u.Email!, "TechStore : code d'activation", $"Votre code de vérification TechStore : {code}. Il expire dans quelques minutes.");
        TempData[ok ? "Succes" : "Erreur"] = ok ? "Code envoyé. Saisissez-le pour activer la double authentification." : "L'e-mail n'a pas pu être envoyé.";
        TempData["CodeEnvoye"] = ok;
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Étape 2 : le code reçu active la double authentification.</summary>
    [HttpPost, Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("auth")]
    public async Task<IActionResult> Activer(string? code)
    {
        var u = await _users.GetUserAsync(User);
        if (u is null) return Challenge();
        code = (code ?? "").Replace(" ", "");
        if (!await _users.VerifyTwoFactorTokenAsync(u, TokenOptions.DefaultEmailProvider, code))
        {
            TempData["Erreur"] = "Code incorrect ou expiré. Demandez un nouveau code.";
            return RedirectToAction(nameof(Index));
        }
        await _users.SetTwoFactorEnabledAsync(u, true);
        await _signIn.RefreshSignInAsync(u);
        await _journal.AjouterAsync("Double authentification activée", u.Email);
        TempData["Succes"] = "Double authentification activée : un code vous sera envoyé par e-mail à chaque connexion.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Désactivation : le mot de passe actuel est exigé.</summary>
    [HttpPost, Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("auth")]
    public async Task<IActionResult> Desactiver(string? motDePasse)
    {
        var u = await _users.GetUserAsync(User);
        if (u is null) return Challenge();
        if (string.IsNullOrEmpty(motDePasse) || !await _users.CheckPasswordAsync(u, motDePasse))
        {
            TempData["Erreur"] = "Mot de passe incorrect : la double authentification reste active.";
            return RedirectToAction(nameof(Index));
        }
        await _users.SetTwoFactorEnabledAsync(u, false);
        await _signIn.RefreshSignInAsync(u);
        await _journal.AjouterAsync("Double authentification désactivée", u.Email);
        TempData["Succes"] = "Double authentification désactivée.";
        return RedirectToAction(nameof(Index));
    }
}
