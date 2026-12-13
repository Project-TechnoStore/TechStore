using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TechStore.Data;
using TechStore.Models;
using TechStore.ViewModels;

namespace TechStore.Controllers;

/// <summary>Catalogue public : liste, recherche, filtres (LINQ — TP 5), détails et comparaison.</summary>
public class ProduitController : Controller
{
    private readonly TechStoreDbContext _db;
    public ProduitController(TechStoreDbContext db) => _db = db;

    // GET /catalogue  et  GET /Produit/Index
    [HttpGet("catalogue")]
    [HttpGet("Produit/Index")]
    public async Task<IActionResult> Index([FromQuery] CatalogueViewModel criteres)
    {
        // 14.2 — les critères sont appliqués avant la matérialisation : la requête SQL ne renvoie que le nécessaire.
        IQueryable<Produit> requete = _db.Produits.AsNoTracking().Include(p => p.Categorie).Where(p => p.Actif);

        if (!string.IsNullOrWhiteSpace(criteres.Q))
        {
            var q = criteres.Q.Trim();
            requete = requete.Where(p => p.Nom.Contains(q) || p.Marque.Contains(q) || p.Reference.Contains(q) || p.Description.Contains(q));
        }
        if (!string.IsNullOrWhiteSpace(criteres.Categorie))
            requete = requete.Where(p => p.Categorie!.Slug == criteres.Categorie);
        var prix = Produit.PrixEffectif(DateTime.UtcNow);   // prix promotionnel pris en compte (filtres et tri)
        var maintenant = DateTime.UtcNow;
        if (criteres.PrixMin is { } min) requete = requete.Where(p => (p.PrixPromo != null && p.PrixPromo < p.Prix && (p.PromoDebut == null || p.PromoDebut <= maintenant) && (p.PromoFin == null || p.PromoFin > maintenant) ? p.PrixPromo.Value : p.Prix) >= min);
        if (criteres.PrixMax is { } max) requete = requete.Where(p => (p.PrixPromo != null && p.PrixPromo < p.Prix && (p.PromoDebut == null || p.PromoDebut <= maintenant) && (p.PromoFin == null || p.PromoFin > maintenant) ? p.PrixPromo.Value : p.Prix) <= max);
        if (criteres.EnStock) requete = requete.Where(p => p.Stock > 0);

        requete = criteres.Tri switch
        {
            "prix-asc" => requete.OrderBy(prix),
            "prix-desc" => requete.OrderByDescending(prix),
            "nom" => requete.OrderBy(p => p.Nom),
            "nouveautes" => requete.OrderByDescending(p => p.DateCreation),
            _ => requete.OrderByDescending(p => p.EnVedette).ThenByDescending(p => p.Stock > 0).ThenBy(p => p.Nom)
        };

        criteres.Produits = await requete.ToListAsync();
        criteres.Total = criteres.Produits.Count;
        criteres.Categories = await _db.Categories.AsNoTracking().OrderBy(c => c.Ordre).ThenBy(c => c.Nom).ToListAsync();
        criteres.CategorieActive = criteres.Categories.FirstOrDefault(c => c.Slug == criteres.Categorie);
        criteres.PrixPlafond = await _db.Produits.Where(p => p.Actif).MaxAsync(p => (decimal?)p.Prix) ?? 0;

        return View(criteres);
    }

    // GET /catalogue/5 — route par attribut avec contrainte de type (13.1)
    [HttpGet("catalogue/{id:int}")]
    [HttpGet("Produit/Details/{id:int}")]
    public async Task<IActionResult> Details(int id)
    {
        var produit = await _db.Produits.AsNoTracking().Include(p => p.Categorie).Include(p => p.Photos)
            .FirstOrDefaultAsync(p => p.Id == id && p.Actif);
        if (produit is null) return NotFound();   // T08 — produit inexistant ou désactivé → 404

        var similaires = await _db.Produits.AsNoTracking().Include(p => p.Categorie)
            .Where(p => p.Actif && p.CategorieId == produit.CategorieId && p.Id != id)
            .OrderBy(p => Math.Abs(p.Prix - produit.Prix)).Take(4).ToListAsync();

        // Produits suivis par le client connecté (alertes en attente) pour afficher l'état des boutons.
        var uid = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        ViewBag.Suivis = uid is null ? new List<TypeAlerte>() : await _db.AlertesProduit
            .Where(a => a.UtilisateurId == uid && a.ProduitId == id && a.DateDeclenchement == null).Select(a => a.Type).ToListAsync();
        return View(new ProduitDetailsViewModel { Produit = produit, Similaires = similaires });
    }

    // GET /comparer?ids=1&ids=2 — F04 : comparaison limitée à une même catégorie (T12)
    [HttpGet("comparer")]
    public async Task<IActionResult> Comparer([FromQuery] int[] ids)
    {
        var vm = new ComparaisonViewModel();
        var selection = ids.Distinct().Take(4).ToArray();
        if (selection.Length == 0) return View(vm);

        var produits = await _db.Produits.AsNoTracking().Include(p => p.Categorie)
            .Where(p => selection.Contains(p.Id) && p.Actif).ToListAsync();

        if (produits.Select(p => p.CategorieId).Distinct().Count() > 1)
        {
            vm.Erreur = "Seuls les produits d'une même catégorie peuvent être comparés.";
            produits = produits.Where(p => p.CategorieId == produits[0].CategorieId).ToList();
        }

        vm.Produits = produits;
        vm.Cles = produits.SelectMany(p => p.ListeCaracteristiques().Select(c => c.Key)).Distinct().ToList();
        return View(vm);
    }
}
