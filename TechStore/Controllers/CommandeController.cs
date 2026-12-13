using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TechStore.Data;
using TechStore.Models;
using TechStore.Services;
using TechStore.ViewModels;

namespace TechStore.Controllers;

/// <summary>F06 — commande, confirmation et historique. Réservé aux utilisateurs authentifiés.</summary>
[Authorize]
public class CommandeController : Controller
{
    private readonly ICommandeService _commandes;
    private readonly IPanierService _panier;
    private readonly TechStoreDbContext _db;
    private readonly IPaiementStripeService _stripe;
    private readonly IPromoService _promos;

    public CommandeController(ICommandeService commandes, IPanierService panier, TechStoreDbContext db, IPaiementStripeService stripe, IPromoService promos)
    {
        _promos = promos;
        _commandes = commandes;
        _panier = panier;
        _db = db;
        _stripe = stripe;
    }

    private string UtilisateurId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private bool EstAdmin => User.IsInRole(Roles.Administrateur);

    [HttpGet]
    public async Task<IActionResult> Checkout()
    {
        var panier = await _panier.ObtenirAsync();
        if (panier is null || panier.Lignes.Count == 0)
        {
            TempData["Erreur"] = "Votre panier est vide.";
            return RedirectToAction("Index", "Panier");
        }
        var u = await _db.Users.FindAsync(UtilisateurId);
        ViewBag.CarteDisponible = _stripe.Disponible; ViewBag.ModeDemo = _stripe.ModeDemo;
        var vm = new CheckoutViewModel { Panier = panier, NomComplet = u?.NomComplet ?? "", Ville = u?.Ville ?? "" };
        await AppliquerPromoAsync(vm);
        return View(vm);
    }

    // POST /Commande/Confirmer — séquence : Controller → CommandeService → DbContext (transaction)
    [HttpPost]
    public async Task<IActionResult> Confirmer(CheckoutViewModel saisie)
    {
        ViewBag.CarteDisponible = _stripe.Disponible; ViewBag.ModeDemo = _stripe.ModeDemo;
        if (!ModelState.IsValid)
        {
            saisie.Panier = await _panier.ObtenirAsync();
            await AppliquerPromoAsync(saisie);
            return View(nameof(Checkout), saisie);
        }

        var resultat = await _commandes.ConfirmerAsync(UtilisateurId, saisie);
        if (!resultat.Succes)
        {
            TempData["Erreur"] = resultat.Erreur;
            saisie.Panier = await _panier.ObtenirAsync();
            if (saisie.Panier is null || saisie.Panier.Lignes.Count == 0) return RedirectToAction("Index", "Panier");
            await AppliquerPromoAsync(saisie);
            ModelState.AddModelError(string.Empty, resultat.Erreur!);
            return View(nameof(Checkout), saisie);
        }
        var commande = resultat.Commande!;
        if (commande.Statut == StatutCommande.AttentePaiement)
        {
            // Carte : redirection vers la page de paiement sécurisée de Stripe.
            var (ok, url, erreur) = await _stripe.CreerSessionAsync(commande.Id, "client", HttpContext.RequestAborted);
            if (ok && url is not null) return PaiementController.RedirectStripe(url);
            TempData["Erreur"] = erreur + " Votre commande est enregistrée : reprenez le paiement ci-dessous ou annulez-la.";
            return RedirectToAction(nameof(Details), new { id = commande.Id });
        }
        return RedirectToAction(nameof(Confirmation), new { id = commande.Id });
    }

    private async Task AppliquerPromoAsync(CheckoutViewModel vm)
    {
        if (vm.Panier?.CodePromo is null) return;
        var e = await _promos.EvaluerAsync(vm.Panier.CodePromo, vm.SousTotal);
        vm.Remise = e.Remise;
        vm.RefusPromo = e.Refus;
    }

    /// <summary>Bon de livraison imprimable (sans prix), réservé à l'administration.</summary>
    [HttpGet, Authorize(Roles = Roles.Administrateur)]
    public async Task<IActionResult> BonLivraison(int id)
    {
        var c = await _commandes.ObtenirAsync(id, UtilisateurId, true);
        return c is null ? NotFound() : View(c);
    }

    [HttpGet]
    public async Task<IActionResult> Confirmation(int id)
    {
        var c = await _commandes.ObtenirAsync(id, UtilisateurId, EstAdmin);
        return c is null ? NotFound() : View(c);
    }

    [HttpGet("mes-commandes")]
    public async Task<IActionResult> MesCommandes()
    {
        var liste = await _db.Commandes.AsNoTracking().Include(c => c.Lignes).Include(c => c.Paiement)
            .Where(c => c.UtilisateurId == UtilisateurId)
            .OrderByDescending(c => c.Date).ToListAsync();
        return View(liste);
    }

    // RG09 / T10 — modifier l'id dans l'URL ne donne pas accès à la commande d'un autre client.
    [HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        var c = await _commandes.ObtenirAsync(id, UtilisateurId, EstAdmin);
        return c is null ? NotFound() : View(c);
    }

    /// <summary>F11 — récapitulatif imprimable / exportable en PDF via la boîte d'impression du navigateur.</summary>
    [HttpGet]
    public async Task<IActionResult> Facture(int id)
    {
        var c = await _commandes.ObtenirAsync(id, UtilisateurId, EstAdmin);
        return c is null ? NotFound() : View(c);
    }

    [HttpPost]
    public async Task<IActionResult> Annuler(int id)
    {
        var r = await _commandes.AnnulerAsync(id, UtilisateurId, EstAdmin);
        TempData[r.Succes ? "Succes" : "Erreur"] = r.Message;
        return RedirectToAction(nameof(Details), new { id });
    }
}
