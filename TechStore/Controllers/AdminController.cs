using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TechStore.Data;
using TechStore.Models;
using TechStore.ViewModels;

namespace TechStore.Controllers;

/// <summary>F09 — tableau de bord de l'administrateur.</summary>
[Authorize(Roles = Roles.Administrateur)]
public class AdminController : Controller
{
    private readonly TechStoreDbContext _db;
    public AdminController(TechStoreDbContext db) => _db = db;

    public async Task<IActionResult> Index()
    {
        var commandes = await _db.Commandes.AsNoTracking()
            .Include(c => c.Paiement).Include(c => c.Utilisateur)
            .Include(c => c.Lignes).ThenInclude(l => l.Produit).ThenInclude(p => p!.Categorie)
            .ToListAsync();

        // T13 — distinguer les commandes payées des autres
        var payees = commandes.Where(c => c.Statut != StatutCommande.Annulee && c.Paiement?.Statut == StatutPaiement.Accepte).ToList();
        var fr = new CultureInfo("fr-FR");
        var debut = DateTime.UtcNow.Date.AddDays(-13);

        var vm = new DashboardViewModel
        {
            NombreCommandes = commandes.Count,
            CommandesEnCours = commandes.Count(c => c.Statut is StatutCommande.Confirmee or StatutCommande.EnPreparation or StatutCommande.Expediee),
            ChiffreAffairesPaye = payees.Sum(c => c.Total),
            PanierMoyen = payees.Count == 0 ? 0 : payees.Average(c => c.Total),
            NombreProduitsActifs = await _db.Produits.CountAsync(p => p.Actif),
            Ruptures = await _db.Produits.AsNoTracking().Include(p => p.Categorie).Where(p => p.Actif && p.Stock == 0).ToListAsync(),
            StockFaible = await _db.Produits.AsNoTracking().Include(p => p.Categorie).Where(p => p.Actif && p.Stock > 0 && p.Stock <= p.SeuilAlerte).OrderBy(p => p.Stock).ToListAsync(),
            Dernieres = commandes.OrderByDescending(c => c.Date).Take(6).ToList(),
            ParStatut = Enum.GetValues<StatutCommande>().ToDictionary(s => s.Libelle(), s => commandes.Count(c => c.Statut == s)),
            VentesParJour = Enumerable.Range(0, 14).Select(i => debut.AddDays(i))
                .Select(j => (j.ToString("dd MMM", fr), payees.Where(c => c.Date.Date == j).Sum(c => c.Total))).ToList(),
            VentesParCategorie = payees.SelectMany(c => c.Lignes)
                .GroupBy(l => l.Produit?.Categorie?.Nom ?? "Autre")
                .Select(g => (g.Key, g.Sum(l => l.SousTotal)))
                .OrderByDescending(x => x.Item2).ToList()
        };
        return View(vm);
    }
}
