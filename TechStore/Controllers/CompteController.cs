using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TechStore.Data;
using TechStore.Models;
using TechStore.Services;
using TechStore.ViewModels;

namespace TechStore.Controllers;

/// <summary>F01 — inscription, connexion, déconnexion et profil, avec ASP.NET Core Identity.</summary>
public class CompteController : Controller
{
    private readonly UserManager<Utilisateur> _users;
    private readonly SignInManager<Utilisateur> _signIn;
    private readonly IPanierService _panier;
    private readonly TechStoreDbContext _db;
    private readonly IEnvoiEmail _email;
    private readonly IJournalService _journal;
    private readonly IFileNotifications _notifs;

    public CompteController(UserManager<Utilisateur> users, SignInManager<Utilisateur> signIn, IPanierService panier, TechStoreDbContext db,
        IEnvoiEmail email, IJournalService journal, IFileNotifications notifs)
    {
        _notifs = notifs;
        _email = email;
        _journal = journal;
        _users = users;
        _signIn = signIn;
        _panier = panier;
        _db = db;
    }

    [HttpGet]
    public IActionResult Connexion(string? returnUrl = null) => View(new ConnexionViewModel { ReturnUrl = returnUrl });

    [HttpPost, Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("auth")]
    public async Task<IActionResult> Connexion(ConnexionViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);

        var r = await _signIn.PasswordSignInAsync(vm.Email, vm.MotDePasse, vm.SeSouvenir, lockoutOnFailure: true);
        if (r.IsLockedOut)
        {
            var bloque = await _users.FindByEmailAsync(vm.Email);
            ModelState.AddModelError(string.Empty, bloque?.LockoutEnd > DateTimeOffset.UtcNow.AddYears(10)
                ? "Ce compte est suspendu. Contactez le service client."
                : "Compte temporairement verrouillé après plusieurs échecs. Réessayez dans quelques minutes.");
            return View(vm);
        }
        if (r.RequiresTwoFactor)
        {
            // Mot de passe correct : un code est envoyé par e-mail avant d'ouvrir la session.
            var u2 = await _signIn.GetTwoFactorAuthenticationUserAsync();
            if (u2 is null || !await EnvoyerCodeAsync(u2))
            {
                ModelState.AddModelError(string.Empty, "Le code de vérification n'a pas pu être envoyé. Réessayez plus tard.");
                return View(vm);
            }
            return RedirectToAction(nameof(Verification), new { returnUrl = vm.ReturnUrl, seSouvenir = vm.SeSouvenir });
        }
        if (!r.Succeeded)
        {
            ModelState.AddModelError(string.Empty, "E-mail ou mot de passe incorrect.");
            return View(vm);
        }

        var u = await _users.FindByEmailAsync(vm.Email);
        return await ApresConnexionAsync(u!, vm.ReturnUrl);
    }

    private async Task<IActionResult> ApresConnexionAsync(Utilisateur u, string? returnUrl)
    {
        await _panier.FusionnerPanierInviteAsync(u.Id);   // le panier invité est conservé (3.2)
        TempData["Succes"] = $"Bienvenue, {u.NomComplet} !";
        var admin = await _users.IsInRoleAsync(u, Roles.Administrateur);
        if (admin) await _journal.AjouterAsync("Connexion administrateur", u.Email, u.TwoFactorEnabled ? "Avec code e-mail" : "Mot de passe seul");

        if (Url.IsLocalUrl(returnUrl)) return LocalRedirect(returnUrl);
        return admin ? RedirectToAction("Index", "Admin") : RedirectToAction("Index", "Home");
    }

    private async Task<bool> EnvoyerCodeAsync(Utilisateur u)
    {
        var code = await _users.GenerateTwoFactorTokenAsync(u, TokenOptions.DefaultEmailProvider);
        return await _email.EnvoyerAsync(u.Email!, "TechStore : code de connexion",
            $"Votre code de connexion TechStore : {code}. Si vous n'êtes pas à l'origine de cette connexion, changez votre mot de passe.");
    }

    [HttpGet]
    public async Task<IActionResult> Verification(string? returnUrl = null, bool seSouvenir = false)
    {
        var u = await _signIn.GetTwoFactorAuthenticationUserAsync();
        if (u is null) return RedirectToAction(nameof(Connexion));
        ViewBag.ReturnUrl = returnUrl;
        ViewBag.SeSouvenir = seSouvenir;
        ViewBag.ModeDev = _email.ModeDeveloppement;
        return View();
    }

    [HttpPost, Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("auth")]
    public async Task<IActionResult> Verification(string? code, string? returnUrl = null, bool seSouvenir = false, bool renvoyer = false)
    {
        var u = await _signIn.GetTwoFactorAuthenticationUserAsync();
        if (u is null) return RedirectToAction(nameof(Connexion));
        ViewBag.ReturnUrl = returnUrl;
        ViewBag.SeSouvenir = seSouvenir;
        ViewBag.ModeDev = _email.ModeDeveloppement;
        if (renvoyer)
        {
            TempData[await EnvoyerCodeAsync(u) ? "Succes" : "Erreur"] = "Un nouveau code vous a été envoyé.";
            return RedirectToAction(nameof(Verification), new { returnUrl, seSouvenir });
        }
        var r = await _signIn.TwoFactorSignInAsync(TokenOptions.DefaultEmailProvider, (code ?? "").Replace(" ", ""), seSouvenir, rememberClient: false);
        if (r.Succeeded) return await ApresConnexionAsync(u, returnUrl);
        ModelState.AddModelError(string.Empty, r.IsLockedOut
            ? "Trop d'essais : compte verrouillé pendant quelques minutes."
            : "Code incorrect ou expiré.");
        return View();
    }

    [HttpGet]
    public IActionResult Inscription(string? returnUrl = null) => View(new InscriptionViewModel { ReturnUrl = returnUrl });

    [HttpPost, Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("auth")]
    public async Task<IActionResult> Inscription(InscriptionViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);

        var u = new Utilisateur { UserName = vm.Email, Email = vm.Email, NomComplet = vm.NomComplet.Trim() };
        var r = await _users.CreateAsync(u, vm.MotDePasse);
        if (!r.Succeeded)
        {
            foreach (var e in r.Errors)
                ModelState.AddModelError(e.Code.Contains("Email") || e.Code.Contains("UserName") ? nameof(vm.Email) : nameof(vm.MotDePasse), Traduire(e));
            return View(vm);
        }

        await _users.AddToRoleAsync(u, Roles.Client);   // l'inscription fait passer le Visiteur au rôle Client
        _notifs.Publier(new EvtCompte(u.Id, ActionCompte.Inscription, null));
        await _signIn.SignInAsync(u, isPersistent: false);
        await _panier.FusionnerPanierInviteAsync(u.Id);
        TempData["Succes"] = "Votre compte est créé. Bienvenue sur TechStore !";
        return Url.IsLocalUrl(vm.ReturnUrl) ? LocalRedirect(vm.ReturnUrl) : RedirectToAction("Index", "Home");
    }

    [HttpPost]
    public async Task<IActionResult> Deconnexion()
    {
        await _signIn.SignOutAsync();
        TempData["Succes"] = "Vous êtes déconnecté.";
        return RedirectToAction("Index", "Home");
    }

    [Authorize, HttpGet]
    public async Task<IActionResult> Profil()
    {
        var u = await _users.GetUserAsync(User);
        if (u is null) return Challenge();
        return View(new ProfilViewModel
        {
            NomComplet = u.NomComplet, Ville = u.Ville, Email = u.Email!, DateInscription = u.DateInscription,
            NombreCommandes = await _db.Commandes.CountAsync(c => c.UtilisateurId == u.Id)
        });
    }

    [Authorize, HttpPost]
    public async Task<IActionResult> Profil(ProfilViewModel vm)
    {
        var u = await _users.GetUserAsync(User);
        if (u is null) return Challenge();
        if (!ModelState.IsValid)
        {
            vm.Email = u.Email!;
            vm.DateInscription = u.DateInscription;
            return View(vm);
        }
        u.NomComplet = vm.NomComplet.Trim();
        u.Ville = vm.Ville?.Trim();
        await _users.UpdateAsync(u);
        TempData["Succes"] = "Profil mis à jour.";
        return RedirectToAction(nameof(Profil));
    }

    [HttpGet]
    public IActionResult AccesRefuse() => View();

    private static string Traduire(IdentityError e) => e.Code switch
    {
        "DuplicateUserName" or "DuplicateEmail" => "Cette adresse e-mail est déjà utilisée.",
        "PasswordTooShort" => "Le mot de passe doit contenir au moins 8 caractères.",
        "PasswordRequiresDigit" => "Le mot de passe doit contenir au moins un chiffre.",
        "PasswordRequiresUpper" => "Le mot de passe doit contenir au moins une majuscule.",
        "PasswordRequiresLower" => "Le mot de passe doit contenir au moins une minuscule.",
        _ => e.Description
    };
}
