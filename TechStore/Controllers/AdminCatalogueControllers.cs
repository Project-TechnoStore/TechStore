using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using TechStore.Data;
using TechStore.Models;
using TechStore.Services;

namespace TechStore.Controllers;

// ───────────── Catégories ─────────────

public class CategorieFormViewModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Le nom est obligatoire."), StringLength(60)]
    public string Nom { get; set; } = string.Empty;

    [StringLength(60), RegularExpression("^[a-z0-9-]*$", ErrorMessage = "Minuscules, chiffres et tirets uniquement.")]
    [Display(Name = "Adresse (slug)")]
    public string? Slug { get; set; }

    [Required, StringLength(40)]
    [Display(Name = "Icône")]
    public string Icone { get; set; } = "package";

    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever] public string? ImageUrl { get; set; }
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever] public int NombreProduits { get; set; }

    /// <summary>Icônes Lucide proposées (liste fermée : aucune valeur libre n'arrive dans la page).</summary>
    public static readonly string[] Icones =
    {
        "package", "cpu", "circuit-board", "memory-stick", "hard-drive", "monitor", "laptop", "keyboard", "mouse", "headphones",
        "gamepad-2", "plug-zap", "box", "fan", "wifi", "printer", "speaker", "webcam", "smartphone", "tablet", "server", "cable", "battery-charging", "usb"
    };
}

[Authorize(Roles = Roles.Administrateur)]
public class AdminCategoriesController : Controller
{
    private readonly TechStoreDbContext _db;
    private readonly IPhotoProduitService _photos;
    private readonly IJournalService _journal;

    public AdminCategoriesController(TechStoreDbContext db, IPhotoProduitService photos, IJournalService journal)
    {
        _db = db; _photos = photos; _journal = journal;
    }

    public async Task<IActionResult> Index() =>
        View(await _db.Categories.AsNoTracking().OrderBy(c => c.Ordre).ThenBy(c => c.Nom)
            .Select(c => new CategorieFormViewModel { Id = c.Id, Nom = c.Nom, Slug = c.Slug, Icone = c.Icone, ImageUrl = c.ImageUrl, NombreProduits = c.Produits.Count })
            .ToListAsync());

    [HttpGet] public IActionResult Create() => View("Form", new CategorieFormViewModel());

    [HttpPost, RequestSizeLimit(4 * 1024 * 1024)]
    public async Task<IActionResult> Create(CategorieFormViewModel vm, IFormFile? photo)
    {
        vm.Slug = Slug(string.IsNullOrWhiteSpace(vm.Slug) ? vm.Nom : vm.Slug);
        await ValiderAsync(vm);
        if (!ModelState.IsValid) return View("Form", vm);
        var c = new Categorie { Nom = vm.Nom.Trim(), Slug = vm.Slug, Icone = vm.Icone, Ordre = (await _db.Categories.MaxAsync(x => (int?)x.Ordre) ?? 0) + 1 };
        if (photo is not null && !await PhotoAsync(c, photo)) return View("Form", vm);
        _db.Categories.Add(c);
        await _db.SaveChangesAsync();
        await _journal.AjouterAsync("Catégorie créée", c.Nom, "/catalogue?categorie=" + c.Slug);
        TempData["Succes"] = $"Catégorie « {c.Nom} » créée.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var c = await _db.Categories.FindAsync(id);
        if (c is null) return NotFound();
        return View("Form", new CategorieFormViewModel { Id = c.Id, Nom = c.Nom, Slug = c.Slug, Icone = c.Icone, ImageUrl = c.ImageUrl, NombreProduits = await _db.Produits.CountAsync(p => p.CategorieId == id) });
    }

    [HttpPost, RequestSizeLimit(4 * 1024 * 1024)]
    public async Task<IActionResult> Edit(int id, CategorieFormViewModel vm, IFormFile? photo, bool retirerPhoto = false)
    {
        var c = await _db.Categories.FindAsync(id);
        if (c is null) return NotFound();
        vm.Id = id;
        vm.ImageUrl = c.ImageUrl;
        vm.Slug = Slug(string.IsNullOrWhiteSpace(vm.Slug) ? vm.Nom : vm.Slug);
        await ValiderAsync(vm);
        if (!ModelState.IsValid) return View("Form", vm);
        var avant = $"{c.Nom} ({c.Slug})";
        c.Nom = vm.Nom.Trim();
        c.Slug = vm.Slug;
        c.Icone = vm.Icone;
        if (retirerPhoto && c.ImageUrl is not null) { _photos.SupprimerFichier(c.ImageUrl); c.ImageUrl = null; }
        if (photo is not null && !await PhotoAsync(c, photo)) return View("Form", vm);
        await _db.SaveChangesAsync();
        await _journal.AjouterAsync("Catégorie modifiée", c.Nom, $"Avant : {avant}");
        TempData["Succes"] = $"Catégorie « {c.Nom} » enregistrée.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Monte ou descend une catégorie d'un rang (ordre des menus et de l'accueil).</summary>
    [HttpPost]
    public async Task<IActionResult> Deplacer(int id, int sens)
    {
        var liste = await _db.Categories.OrderBy(c => c.Ordre).ThenBy(c => c.Nom).ToListAsync();
        var i = liste.FindIndex(c => c.Id == id);
        var j = i + Math.Sign(sens);
        if (i >= 0 && j >= 0 && j < liste.Count)
        {
            (liste[i], liste[j]) = (liste[j], liste[i]);
            for (var k = 0; k < liste.Count; k++) liste[k].Ordre = k + 1;
            await _db.SaveChangesAsync();
            await _journal.AjouterAsync("Catégories réordonnées", liste[j].Nom, $"Position {j + 1}");
        }
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Suppression possible uniquement pour une catégorie vide (les produits ne sont jamais supprimés).</summary>
    [HttpPost]
    public async Task<IActionResult> Supprimer(int id)
    {
        var c = await _db.Categories.FindAsync(id);
        if (c is null) return NotFound();
        if (await _db.Produits.AnyAsync(p => p.CategorieId == id))
        {
            TempData["Erreur"] = $"« {c.Nom} » contient des produits : déplacez-les d'abord vers une autre catégorie.";
            return RedirectToAction(nameof(Index));
        }
        _photos.SupprimerFichier(c.ImageUrl);
        _db.Categories.Remove(c);
        await _db.SaveChangesAsync();
        await _journal.AjouterAsync("Catégorie supprimée", c.Nom);
        TempData["Succes"] = $"Catégorie « {c.Nom} » supprimée.";
        return RedirectToAction(nameof(Index));
    }

    private async Task ValiderAsync(CategorieFormViewModel vm)
    {
        if (!CategorieFormViewModel.Icones.Contains(vm.Icone)) ModelState.AddModelError(nameof(vm.Icone), "Choisissez une icône de la liste.");
        if (string.IsNullOrEmpty(vm.Slug)) ModelState.AddModelError(nameof(vm.Slug), "Adresse invalide.");
        else if (await _db.Categories.AnyAsync(c => c.Slug == vm.Slug && c.Id != vm.Id)) ModelState.AddModelError(nameof(vm.Slug), "Cette adresse est déjà utilisée.");
        if (await _db.Categories.AnyAsync(c => c.Nom == vm.Nom.Trim() && c.Id != vm.Id)) ModelState.AddModelError(nameof(vm.Nom), "Ce nom existe déjà.");
    }

    private async Task<bool> PhotoAsync(Categorie c, IFormFile photo)
    {
        var (r, url) = await _photos.EnregistrerFichierAsync(photo, "categories", c.Slug, HttpContext.RequestAborted);
        if (!r.Succes) { ModelState.AddModelError("photo", r.Message); return false; }
        _photos.SupprimerFichier(c.ImageUrl);
        c.ImageUrl = url;
        return true;
    }

    public static string Slug(string s)
    {
        var d = s.Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder();
        foreach (var ch in d)
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(ch));
        var r = Regex.Replace(sb.ToString(), "[^a-z0-9]+", "-").Trim('-');
        return r.Length > 60 ? r[..60] : r;
    }
}

// ───────────── Stock : réapprovisionnement et historique ─────────────

[Authorize(Roles = Roles.Administrateur)]
public class AdminStockController : Controller
{
    public const int ParPage = 50;
    private readonly TechStoreDbContext _db;
    private readonly IStockService _stock;
    private readonly IJournalService _journal;

    public AdminStockController(TechStoreDbContext db, IStockService stock, IJournalService journal)
    {
        _db = db; _stock = stock; _journal = journal;
    }

    /// <summary>Produits actifs à réapprovisionner (stock ≤ seuil d'alerte), ruptures en premier.</summary>
    public async Task<IActionResult> Index()
    {
        ViewBag.Ventes30j = await _db.LignesCommande
            .Where(l => l.Commande!.Date >= DateTime.UtcNow.AddDays(-30) && l.Commande.Statut != StatutCommande.Annulee)
            .GroupBy(l => l.ProduitId).Select(g => new { g.Key, N = g.Sum(l => l.Quantite) })
            .ToDictionaryAsync(x => x.Key, x => x.N);
        return View(await _db.Produits.AsNoTracking().Include(p => p.Categorie)
            .Where(p => p.Actif && p.Stock <= p.SeuilAlerte)
            .OrderBy(p => p.Stock).ThenBy(p => p.Nom).ToListAsync());
    }

    /// <summary>Réception de marchandise : ajoute la quantité reçue et peut ajuster le seuil d'alerte.</summary>
    [HttpPost]
    public async Task<IActionResult> Recevoir(int id, int quantite, int? seuil, string? note)
    {
        var p = await _db.Produits.FindAsync(id);
        if (p is null) return NotFound();
        if (quantite is < 0 or > 10_000) { TempData["Erreur"] = "Quantité invalide (0 à 10 000)."; return RedirectToAction(nameof(Index)); }
        if (quantite > 0)
            await _stock.AjusterAsync(id, quantite, MotifStock.Reception, string.IsNullOrWhiteSpace(note) ? "Réception fournisseur" : note.Trim());
        if (seuil is >= 0 and <= 10_000 && seuil != p.SeuilAlerte)
        {
            await _db.Produits.Where(x => x.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.SeuilAlerte, seuil.Value));
        }
        await _journal.AjouterAsync("Réception de stock", p.Nom, $"+{quantite}{(seuil is not null && seuil != p.SeuilAlerte ? $", seuil {p.SeuilAlerte} → {seuil}" : "")}");
        TempData["Succes"] = quantite > 0 ? $"{quantite} unité(s) de « {p.Nom} » ajoutée(s) au stock." : $"Seuil de « {p.Nom} » mis à jour.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Historique des mouvements de stock, filtrable par produit et par motif.</summary>
    [HttpGet]
    public async Task<IActionResult> Mouvements(int? produitId, MotifStock? motif, int page = 1)
    {
        var q = _db.MouvementsStock.AsNoTracking().Include(m => m.Produit).AsQueryable();
        if (produitId is not null) q = q.Where(m => m.ProduitId == produitId);
        if (motif is not null) q = q.Where(m => m.Motif == motif);
        var total = await q.CountAsync();
        var pages = Math.Max(1, (total + ParPage - 1) / ParPage);
        page = Math.Clamp(page, 1, pages);
        ViewBag.Produits = new SelectList(await _db.Produits.AsNoTracking().OrderBy(p => p.Nom).Select(p => new { p.Id, p.Nom }).ToListAsync(), "Id", "Nom", produitId);
        ViewBag.ProduitId = produitId;
        ViewBag.Motif = motif;
        ViewBag.Page = page;
        ViewBag.Pages = pages;
        ViewBag.Total = total;
        return View(await q.OrderByDescending(m => m.Date).ThenByDescending(m => m.Id).Skip((page - 1) * ParPage).Take(ParPage).ToListAsync());
    }
}
