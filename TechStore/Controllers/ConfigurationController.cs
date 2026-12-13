using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TechStore.Data;
using TechStore.Models;
using TechStore.Services;
using TechStore.ViewModels;

namespace TechStore.Controllers;

/// <summary>F10 — configurateur PC : service complémentaire accessible une fois connecté (P2).</summary>
[Authorize]
public class ConfigurationController : Controller
{
    private readonly TechStoreDbContext _db;
    private readonly ICompatibiliteService _compat;
    private readonly IPanierService _panier;

    public ConfigurationController(TechStoreDbContext db, ICompatibiliteService compat, IPanierService panier)
    {
        _db = db;
        _compat = compat;
        _panier = panier;
    }

    [HttpGet("configurateur")]
    public async Task<IActionResult> Index()
    {
        var vm = new ConfigurateurViewModel();
        await ChargerAsync(vm);
        return View(vm);
    }

    [HttpPost("configurateur")]
    public async Task<IActionResult> Index(ConfigurateurViewModel vm, string action)
    {
        await ChargerAsync(vm);
        vm.Resultat = _compat.Verifier(vm.Choisis);

        if (action == "ajouter")
        {
            // RG08 — une incompatibilité empêche l'ajout groupé au panier.
            if (!vm.Resultat.EstValide)
            {
                TempData["Erreur"] = "Corrigez les incompatibilités avant d'ajouter la configuration au panier.";
                return View(vm);
            }

            var config = new ConfigurationPC
            {
                UtilisateurId = User.FindFirstValue(ClaimTypes.NameIdentifier)!,
                Nom = string.IsNullOrWhiteSpace(vm.Nom) ? "Ma configuration" : vm.Nom.Trim(),
                Lignes = vm.Choisis.Values.Where(p => p is not null).Select(p => new LigneConfiguration { ProduitId = p!.Id }).ToList()
            };
            _db.ConfigurationsPC.Add(config);
            await _db.SaveChangesAsync();

            foreach (var p in vm.Choisis.Values.Where(p => p is not null))
            {
                var r = await _panier.AjouterAsync(p!.Id);
                if (!r.Succes)
                {
                    TempData["Erreur"] = r.Message;
                    return RedirectToAction("Index", "Panier");
                }
            }
            TempData["Succes"] = $"Configuration « {config.Nom} » ajoutée au panier. Prix et stock seront revérifiés à la commande.";
            return RedirectToAction("Index", "Panier");
        }
        return View(vm);
    }

    private async Task ChargerAsync(ConfigurateurViewModel vm)
    {
        var composants = await _db.Produits.AsNoTracking()
            .Where(p => p.Actif && p.TypeComposant != TypeComposant.Aucun)
            .OrderBy(p => p.Prix).ToListAsync();

        foreach (var t in ConfigurateurViewModel.Emplacements)
        {
            vm.Options[t] = composants.Where(p => p.TypeComposant == t).ToList();
            vm.Selection.TryGetValue(t.ToString(), out var id);
            vm.Choisis[t] = id is null ? null : composants.FirstOrDefault(p => p.Id == id && p.TypeComposant == t);
        }
    }
}
