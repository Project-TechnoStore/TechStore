using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using TechStore.Data;
using TechStore.Models;
using TechStore.Services;
using TechStore.ViewModels;

namespace TechStore.Controllers;

/// <summary>F07 — CRUD du catalogue et gestion du stock (rôle Administrateur, T01).</summary>
[Authorize(Roles = Roles.Administrateur)]
public class AdminProduitsController : Controller
{
    public const int PhotosMax = 6;   // photo principale + 5 photos de galerie

    private readonly TechStoreDbContext _db;
    private readonly IPhotoProduitService _photos;
    private readonly IStockService _stock;
    private readonly IJournalService _journal;

    public AdminProduitsController(TechStoreDbContext db, IPhotoProduitService photos, IStockService stock, IJournalService journal)
    {
        _db = db; _photos = photos; _stock = stock; _journal = journal;
    }

    public async Task<IActionResult> Index(string? q, int? categorieId, string filtre = "tous")
    {
        var maintenant = DateTime.UtcNow;
        var requete = _db.Produits.AsNoTracking().Include(p => p.Categorie).AsQueryable();
        if (!string.IsNullOrWhiteSpace(q)) requete = requete.Where(p => p.Nom.Contains(q) || p.Reference.Contains(q) || p.Marque.Contains(q));
        if (categorieId is not null) requete = requete.Where(p => p.CategorieId == categorieId);
        requete = filtre switch
        {
            "rupture" => requete.Where(p => p.Stock == 0),
            "faible" => requete.Where(p => p.Stock > 0 && p.Stock <= p.SeuilAlerte),
            "promo" => requete.Where(p => p.PrixPromo != null && (p.PromoFin == null || p.PromoFin > maintenant)),
            "inactifs" => requete.Where(p => !p.Actif),
            _ => requete
        };
        ViewBag.Q = q;
        ViewBag.Filtre = filtre;
        ViewBag.CategorieId = categorieId;
        var cats = await _db.Categories.OrderBy(c => c.Ordre).ThenBy(c => c.Nom).ToListAsync();
        ViewBag.Categories = new SelectList(cats, "Id", "Nom", categorieId);
        ViewBag.CategoriesGroupe = new SelectList(cats, "Id", "Nom");
        return View(await requete.OrderBy(p => p.Categorie!.Ordre).ThenBy(p => p.Nom).ToListAsync());
    }

    [HttpGet]
    public async Task<IActionResult> Create() => View(await AvecCategoriesAsync(new ProduitFormViewModel()));

    /// <summary>Création : la photo est obligatoire et contrôlée (signature du fichier) avant tout enregistrement.</summary>
    [HttpPost, RequestSizeLimit(4 * 1024 * 1024)]
    public async Task<IActionResult> Create(ProduitFormViewModel vm, IFormFile? photo)
    {
        if (photo is null || photo.Length == 0)
            ModelState.AddModelError("photo", "Ajoutez la photo du produit.");
        if (await _db.Produits.AnyAsync(p => p.Reference == vm.Reference))
            ModelState.AddModelError(nameof(vm.Reference), "Cette référence existe déjà.");
        if (!ModelState.IsValid) return View(await AvecCategoriesAsync(vm));

        var p = new Produit();
        Appliquer(vm, p);
        p.Stock = 0;
        var r = await _photos.EnregistrerEnvoiAsync(p, photo!, HttpContext.RequestAborted);
        if (!r.Succes)
        {
            ModelState.AddModelError("photo", r.Message + " Choisissez de nouveau la photo.");
            return View(await AvecCategoriesAsync(vm));
        }
        _db.Produits.Add(p);
        await _stock.FixerAsync(p, vm.Stock, MotifStock.Reception, "Stock initial");
        await _db.SaveChangesAsync();
        await _journal.AjouterAsync("Produit créé", $"{p.Reference} · {p.Nom}", $"{p.Prix.Mad()}, stock {p.Stock}");
        TempData["Succes"] = $"Produit « {p.Nom} » créé.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var p = await _db.Produits.Include(x => x.Photos).FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        var vm = new ProduitFormViewModel
        {
            Id = p.Id, Nom = p.Nom, Reference = p.Reference, Marque = p.Marque, Description = p.Description, Prix = p.Prix,
            Stock = p.Stock, SeuilAlerte = p.SeuilAlerte, CategorieId = p.CategorieId, Caracteristiques = p.Caracteristiques, Actif = p.Actif, EnVedette = p.EnVedette,
            TypeComposant = p.TypeComposant, Socket = p.Socket, TypeMemoire = p.TypeMemoire, FormatCarte = p.FormatCarte,
            FormatsSupportes = p.FormatsSupportes, ConsommationW = p.ConsommationW, PuissanceW = p.PuissanceW,
            PrixPromo = p.PrixPromo, PromoDebut = p.PromoDebut?.ToLocalTime().Date, PromoFin = p.PromoFin?.ToLocalTime().Date.AddDays(-1),
            ImageUrl = p.ImageUrl, ImageCredit = p.ImageCredit, Photos = p.Photos.OrderBy(x => x.Ordre).ToList()
        };
        return View(await AvecCategoriesAsync(vm));
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int id, ProduitFormViewModel vm)
    {
        if (id != vm.Id) return BadRequest();   // vérifier l'identifiant (tableau 9)
        var p = await _db.Produits.Include(x => x.Photos).FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        if (await _db.Produits.AnyAsync(x => x.Reference == vm.Reference && x.Id != id))
            ModelState.AddModelError(nameof(vm.Reference), "Cette référence existe déjà.");
        if (!ModelState.IsValid)
        {
            vm.ImageUrl = p.ImageUrl; vm.ImageCredit = p.ImageCredit; vm.Photos = p.Photos.OrderBy(x => x.Ordre).ToList();
            return View(await AvecCategoriesAsync(vm));
        }

        var avant = (p.Prix, p.PrixPromo, p.Stock, p.Actif);
        Appliquer(vm, p);
        await _stock.FixerAsync(p, vm.Stock, MotifStock.Correction, "Modification de la fiche");
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            ModelState.AddModelError(string.Empty, "Ce produit a été modifié entre-temps (par exemple par une commande). Rechargez la page.");
            vm.ImageUrl = p.ImageUrl; vm.ImageCredit = p.ImageCredit; vm.Photos = p.Photos.OrderBy(x => x.Ordre).ToList();
            return View(await AvecCategoriesAsync(vm));
        }
        var changements = new List<string>();
        if (avant.Prix != p.Prix) changements.Add($"prix {avant.Prix.Mad()} → {p.Prix.Mad()}");
        if (avant.PrixPromo != p.PrixPromo) changements.Add($"promo {avant.PrixPromo?.Mad() ?? "aucune"} → {p.PrixPromo?.Mad() ?? "aucune"}");
        if (avant.Stock != p.Stock) changements.Add($"stock {avant.Stock} → {p.Stock}");
        if (avant.Actif != p.Actif) changements.Add(p.Actif ? "réactivé" : "désactivé");
        await _journal.AjouterAsync("Produit modifié", $"{p.Reference} · {p.Nom}", changements.Count == 0 ? "Fiche mise à jour" : string.Join(", ", changements));
        TempData["Succes"] = $"Produit « {p.Nom} » enregistré.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>RG07 / T07 — désactiver plutôt que supprimer : l'historique des commandes est préservé.</summary>
    [HttpPost]
    public async Task<IActionResult> Desactiver(int id)
    {
        var p = await _db.Produits.FindAsync(id);
        if (p is null) return NotFound();
        p.Actif = false;
        await _db.SaveChangesAsync();
        await _journal.AjouterAsync("Produit désactivé", $"{p.Reference} · {p.Nom}");
        TempData["Succes"] = $"« {p.Nom} » est désactivé : il n'apparaît plus dans le catalogue public.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Reactiver(int id)
    {
        var p = await _db.Produits.FindAsync(id);
        if (p is null) return NotFound();
        if (p.ImageUrl is null)
        {
            TempData["Erreur"] = $"« {p.Nom} » n'a pas de photo : ajoutez-en une avant de le rendre visible.";
            return RedirectToAction(nameof(Edit), new { id });
        }
        p.Actif = true;
        await _db.SaveChangesAsync();
        await _journal.AjouterAsync("Produit réactivé", $"{p.Reference} · {p.Nom}");
        TempData["Succes"] = $"« {p.Nom} » est de nouveau visible.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Réapprovisionnement rapide depuis la liste (F07 — gérer le stock).</summary>
    [HttpPost]
    public async Task<IActionResult> AjusterStock(int id, int delta)
    {
        var ok = await _stock.AjusterAsync(id, delta, delta > 0 ? MotifStock.Reception : MotifStock.Correction, "Ajustement rapide depuis la liste");
        if (ok) await _journal.AjouterAsync("Stock ajusté", await _db.Produits.Where(p => p.Id == id).Select(p => p.Reference + " · " + p.Nom).FirstOrDefaultAsync(), (delta > 0 ? "+" : "") + delta);
        TempData[ok ? "Succes" : "Erreur"] = ok ? "Stock mis à jour." : "Le stock ne peut pas devenir négatif.";
        return RedirectToAction(nameof(Index));
    }

    // ───────────── Actions groupées ─────────────

    /// <summary>Applique une action à plusieurs produits cochés dans la liste.</summary>
    [HttpPost]
    public async Task<IActionResult> Groupe(int[] ids, string action, int? categorieId, int? delta, int? pourcentage, DateTime? promoFin, string? returnUrl)
    {
        IActionResult Retour() => Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Index));
        ids = ids.Distinct().Take(500).ToArray();
        if (ids.Length == 0) { TempData["Erreur"] = "Cochez au moins un produit."; return Retour(); }
        var produits = await _db.Produits.Where(p => ids.Contains(p.Id)).ToListAsync();
        string resume;

        switch (action)
        {
            case "activer":
                var sansPhoto = produits.Count(p => p.ImageUrl is null);
                foreach (var p in produits.Where(p => p.ImageUrl is not null)) p.Actif = true;
                resume = $"{produits.Count - sansPhoto} produit(s) activé(s)" + (sansPhoto > 0 ? $" ; {sansPhoto} sans photo laissé(s) désactivé(s)" : "");
                break;
            case "desactiver":
                produits.ForEach(p => p.Actif = false);
                resume = $"{produits.Count} produit(s) désactivé(s)";
                break;
            case "vedette":
            case "retirer-vedette":
                produits.ForEach(p => p.EnVedette = action == "vedette");
                resume = $"{produits.Count} produit(s) {(action == "vedette" ? "mis" : "retiré(s)")} en vedette";
                break;
            case "categorie":
                var cat = categorieId is null ? null : await _db.Categories.FindAsync(categorieId);
                if (cat is null) { TempData["Erreur"] = "Choisissez la catégorie de destination."; return Retour(); }
                produits.ForEach(p => p.CategorieId = cat.Id);
                resume = $"{produits.Count} produit(s) déplacé(s) vers « {cat.Nom} »";
                break;
            case "stock":
                if (delta is null or 0 or < -10_000 or > 10_000) { TempData["Erreur"] = "Indiquez une variation de stock (par exemple 5 ou -2)."; return Retour(); }
                var refuses = 0;
                foreach (var p in produits)
                    if (!await _stock.AjusterAsync(p.Id, delta.Value, delta > 0 ? MotifStock.Reception : MotifStock.Correction, "Action groupée")) refuses++;
                await _journal.AjouterAsync("Action groupée : stock", $"{produits.Count} produit(s)", $"{(delta > 0 ? "+" : "")}{delta}{(refuses > 0 ? $", {refuses} refusé(s)" : "")}");
                TempData[refuses == produits.Count ? "Erreur" : "Succes"] = $"Stock ajusté de {(delta > 0 ? "+" : "")}{delta} sur {produits.Count - refuses} produit(s)" + (refuses > 0 ? $" ; {refuses} refusé(s) : le stock serait devenu négatif." : ".");
                return Retour();
            case "promo":
                if (pourcentage is null or < 1 or > 90) { TempData["Erreur"] = "Indiquez une remise entre 1 et 90 %."; return Retour(); }
                var fin = promoFin is { } f ? DateTime.SpecifyKind(f.Date.AddDays(1), DateTimeKind.Local).ToUniversalTime() : (DateTime?)null;
                if (fin <= DateTime.UtcNow) { TempData["Erreur"] = "La date de fin doit être dans le futur."; return Retour(); }
                foreach (var p in produits)
                {
                    p.PrixPromo = Math.Round(p.Prix * (100 - pourcentage.Value) / 100m, 0, MidpointRounding.AwayFromZero);
                    if (p.PrixPromo >= p.Prix) p.PrixPromo = p.Prix - 1;
                    p.PromoDebut = null;
                    p.PromoFin = fin;
                }
                resume = $"Remise de {pourcentage} % sur {produits.Count} produit(s)" + (promoFin is { } pf ? $" jusqu'au {pf:dd/MM/yyyy}" : "");
                break;
            case "fin-promo":
                foreach (var p in produits) { p.PrixPromo = null; p.PromoDebut = null; p.PromoFin = null; }
                resume = $"Promotion retirée sur {produits.Count} produit(s)";
                break;
            default:
                TempData["Erreur"] = "Choisissez une action.";
                return Retour();
        }
        await _db.SaveChangesAsync();
        await _journal.AjouterAsync("Action groupée", $"{produits.Count} produit(s)", resume + " : " + string.Join(", ", produits.Take(12).Select(p => p.Reference)) + (produits.Count > 12 ? "…" : ""));
        TempData["Succes"] = resume + ".";
        return Retour();
    }

    // ───────────── Photos : principale et galerie ─────────────

    /// <summary>Importe une photo depuis Wikimedia Commons (mots-clés ou titre « File:… »).</summary>
    [HttpPost]
    public async Task<IActionResult> PhotoCommons(int id, string? recherche)
    {
        var p = await _db.Produits.FindAsync(id);
        if (p is null) return NotFound();
        var r = await _photos.ImporterCommonsAsync(p, recherche?.Length > 200 ? recherche[..200] : recherche, HttpContext.RequestAborted);
        if (r.Succes) { await _db.SaveChangesAsync(); await _journal.AjouterAsync("Photo principale remplacée", $"{p.Reference} · {p.Nom}", "Wikimedia Commons"); }
        TempData[r.Succes ? "Succes" : "Erreur"] = r.Message;
        return RedirectToAction(nameof(Edit), new { id });
    }

    /// <summary>Remplace la photo principale (contenu vérifié, 3 Mo maximum).</summary>
    [HttpPost, RequestSizeLimit(4 * 1024 * 1024)]
    public async Task<IActionResult> PhotoEnvoi(int id, IFormFile? photo)
    {
        var p = await _db.Produits.FindAsync(id);
        if (p is null) return NotFound();
        if (photo is null) { TempData["Erreur"] = "Choisissez une image."; return RedirectToAction(nameof(Edit), new { id }); }
        var r = await _photos.EnregistrerEnvoiAsync(p, photo, HttpContext.RequestAborted);
        if (r.Succes) { await _db.SaveChangesAsync(); await _journal.AjouterAsync("Photo principale remplacée", $"{p.Reference} · {p.Nom}", "Envoi"); }
        TempData[r.Succes ? "Succes" : "Erreur"] = r.Message;
        return RedirectToAction(nameof(Edit), new { id });
    }

    /// <summary>Ajoute une ou plusieurs photos à la galerie (5 au maximum en plus de la principale).</summary>
    [HttpPost, RequestSizeLimit(16 * 1024 * 1024)]
    public async Task<IActionResult> GalerieAjouter(int id, List<IFormFile> photos)
    {
        var p = await _db.Produits.Include(x => x.Photos).FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        var place = PhotosMax - 1 - p.Photos.Count;
        if (photos.Count == 0) { TempData["Erreur"] = "Choisissez au moins une image."; return RedirectToAction(nameof(Edit), new { id, ancre = "galerie" }); }
        if (place <= 0) { TempData["Erreur"] = $"La galerie est pleine ({PhotosMax - 1} photos en plus de la principale)."; return RedirectToAction(nameof(Edit), new { id }); }

        var erreurs = new List<string>();
        var ordre = p.Photos.Select(x => x.Ordre).DefaultIfEmpty(0).Max();
        var ajoutees = 0;
        foreach (var f in photos.Take(place))
        {
            var (r, url) = await _photos.EnregistrerFichierAsync(f, "produits", p.Reference, HttpContext.RequestAborted);
            if (!r.Succes) { erreurs.Add(r.Message); continue; }
            p.Photos.Add(new PhotoProduit { Url = url!, Credit = "Photo TechStore", Ordre = ++ordre });
            ajoutees++;
        }
        if (photos.Count > place) erreurs.Add($"{photos.Count - place} photo(s) ignorée(s) : galerie limitée à {PhotosMax - 1}.");
        await _db.SaveChangesAsync();
        if (ajoutees > 0) await _journal.AjouterAsync("Galerie : photos ajoutées", $"{p.Reference} · {p.Nom}", $"{ajoutees} photo(s)");
        if (ajoutees > 0) TempData["Succes"] = $"{ajoutees} photo(s) ajoutée(s) à la galerie.";
        if (erreurs.Count > 0) TempData["Erreur"] = string.Join(" ", erreurs);
        return RedirectToAction(nameof(Edit), new { id });
    }

    /// <summary>Nouvel ordre de la galerie (glisser-déposer ou flèches).</summary>
    [HttpPost]
    public async Task<IActionResult> GalerieOrdre(int id, int[] ordre, int? monter, int? descendre)
    {
        var p = await _db.Produits.Include(x => x.Photos).FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        var liste = p.Photos.OrderBy(x => x.Ordre).ToList();
        if (monter is not null || descendre is not null)
        {
            var i = liste.FindIndex(x => x.Id == (monter ?? descendre));
            var j = i + (monter is not null ? -1 : 1);
            if (i >= 0 && j >= 0 && j < liste.Count) (liste[i], liste[j]) = (liste[j], liste[i]);
        }
        else if (ordre.Length > 0)
        {
            liste = ordre.Select(oid => liste.FirstOrDefault(x => x.Id == oid)).Where(x => x is not null).Select(x => x!)
                .Concat(liste.Where(x => !ordre.Contains(x.Id))).ToList();
        }
        for (var k = 0; k < liste.Count; k++) liste[k].Ordre = k + 1;
        await _db.SaveChangesAsync();
        if (Request.Headers.XRequestedWith == "fetch") return Json(new { ok = true });
        return RedirectToAction(nameof(Edit), new { id });
    }

    /// <summary>La photo de galerie devient la principale ; l'ancienne principale rejoint la galerie.</summary>
    [HttpPost]
    public async Task<IActionResult> GaleriePrincipale(int id, int photoId)
    {
        var p = await _db.Produits.Include(x => x.Photos).FirstOrDefaultAsync(x => x.Id == id);
        var ph = p?.Photos.FirstOrDefault(x => x.Id == photoId);
        if (p is null || ph is null) return NotFound();
        if (p.ImageUrl is null)
        {
            p.ImageUrl = ph.Url; p.ImageCredit = ph.Credit; p.ImageSource = ph.Source;
            _db.PhotosProduit.Remove(ph);
        }
        else
        {
            (p.ImageUrl, ph.Url) = (ph.Url, p.ImageUrl);
            (p.ImageCredit, ph.Credit) = (ph.Credit, p.ImageCredit);
            (p.ImageSource, ph.Source) = (ph.Source, p.ImageSource);
        }
        await _db.SaveChangesAsync();
        await _journal.AjouterAsync("Photo principale changée", $"{p.Reference} · {p.Nom}", "Depuis la galerie");
        TempData["Succes"] = "Photo principale changée.";
        return RedirectToAction(nameof(Edit), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> GalerieSupprimer(int id, int photoId)
    {
        var ph = await _db.PhotosProduit.Include(x => x.Produit).FirstOrDefaultAsync(x => x.Id == photoId && x.ProduitId == id);
        if (ph is null) return NotFound();
        _db.PhotosProduit.Remove(ph);
        await _db.SaveChangesAsync();
        _photos.SupprimerFichier(ph.Url);
        await _journal.AjouterAsync("Galerie : photo supprimée", $"{ph.Produit?.Reference} · {ph.Produit?.Nom}");
        TempData["Succes"] = "Photo retirée de la galerie.";
        return RedirectToAction(nameof(Edit), new { id });
    }

    // ───────────── Export et import ─────────────

    public static readonly string[] ColonnesImport =
        { "Référence", "Nom", "Marque", "Catégorie", "Prix", "Prix promo", "Fin promo", "Stock", "Seuil alerte", "Actif", "Vedette", "Description", "Caractéristiques" };

    [HttpGet]
    public async Task<IActionResult> Export()
    {
        var produits = await _db.Produits.AsNoTracking().Include(p => p.Categorie).OrderBy(p => p.Categorie!.Ordre).ThenBy(p => p.Nom).ToListAsync();
        var fichier = Tableur.Classeur(new FeuilleExcel("Produits", ColonnesImport,
            produits.Select(p => new object?[]
            {
                p.Reference, p.Nom, p.Marque, p.Categorie?.Nom, p.Prix, p.PrixPromo, p.PromoFin?.ToLocalTime().AddSeconds(-1).ToString("dd/MM/yyyy"),
                p.Stock, p.SeuilAlerte, p.Actif, p.EnVedette, p.Description, p.Caracteristiques
            }),
            new[] { FormatColonne.Texte, FormatColonne.Texte, FormatColonne.Texte, FormatColonne.Texte, FormatColonne.Mad, FormatColonne.Mad, FormatColonne.Texte,
                    FormatColonne.Entier, FormatColonne.Entier, FormatColonne.Texte, FormatColonne.Texte, FormatColonne.Texte, FormatColonne.Texte }));
        await _journal.AjouterAsync("Export des produits", $"{produits.Count} produit(s)");
        return File(fichier, Tableur.TypeXlsx, $"techstore-produits-{DateTime.Now:yyyyMMdd}.xlsx");
    }

    [HttpGet]
    public IActionResult Import() => View();

    /// <summary>
    /// Import .xlsx ou .csv : met à jour les produits existants (par référence) ; une nouvelle référence crée un produit
    /// désactivé, à compléter avec sa photo. Une cellule vide ne change pas la valeur existante.
    /// </summary>
    [HttpPost, RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> Import(IFormFile? fichier)
    {
        if (fichier is null || fichier.Length == 0) { ModelState.AddModelError("fichier", "Choisissez un fichier .xlsx ou .csv."); return View(); }
        var ext = Path.GetExtension(fichier.FileName).ToLowerInvariant();
        if (ext is not (".xlsx" or ".csv")) { ModelState.AddModelError("fichier", "Format accepté : .xlsx ou .csv."); return View(); }
        if (fichier.Length > 5 * 1024 * 1024) { ModelState.AddModelError("fichier", "Fichier trop volumineux (5 Mo maximum)."); return View(); }

        List<Dictionary<string, string>> lignes;
        try
        {
            using var flux = fichier.OpenReadStream();
            lignes = Tableur.Lire(flux, fichier.FileName);
        }
        catch (Exception)
        {
            ModelState.AddModelError("fichier", "Le fichier est illisible. Enregistrez-le au format .xlsx ou .csv (UTF-8).");
            return View();
        }
        if (lignes.Count == 0) { ModelState.AddModelError("fichier", "Le fichier ne contient aucune ligne de produit."); return View(); }
        if (lignes.Count > 2000) { ModelState.AddModelError("fichier", "2 000 lignes au maximum par import."); return View(); }
        if (!lignes[0].ContainsKey("reference")) { ModelState.AddModelError("fichier", "Colonne « Référence » introuvable : partez du fichier exporté."); return View(); }

        var categories = await _db.Categories.ToListAsync();
        var refs = lignes.Select(l => l.GetValueOrDefault("reference", "").Trim().ToUpperInvariant()).Where(r => r.Length > 0).ToList();
        var existants = await _db.Produits.Where(p => refs.Contains(p.Reference)).ToDictionaryAsync(p => p.Reference);
        var erreurs = new List<string>();
        int maj = 0, crees = 0, inchanges = 0;

        for (var i = 0; i < lignes.Count; i++)
        {
            var l = lignes[i];
            var n = i + 2;   // numéro de ligne dans le fichier (en-tête = ligne 1)
            string V(string cle) => l.GetValueOrDefault(cle, "").Trim();
            var reference = V("reference").ToUpperInvariant();
            if (reference.Length == 0) { erreurs.Add($"Ligne {n} : référence manquante."); continue; }
            if (reference.Length > 30 || !System.Text.RegularExpressions.Regex.IsMatch(reference, @"^[A-Z0-9\-]+$")) { erreurs.Add($"Ligne {n} : référence « {reference} » invalide."); continue; }

            var nouveau = !existants.TryGetValue(reference, out var p);
            if (nouveau)
            {
                if (V("nom").Length == 0 || V("prix").Length == 0 || V("categorie").Length == 0)
                { erreurs.Add($"Ligne {n} ({reference}) : nouveau produit sans nom, prix ou catégorie."); continue; }
                p = new Produit { Reference = reference, Actif = false };
            }
            var erreurLigne = new List<string>();
            var stockVoulu = p!.Stock;

            if (V("nom") is { Length: > 0 } nom) p.Nom = nom.Length > 120 ? nom[..120] : nom;
            if (V("marque") is { Length: > 0 } marque) p.Marque = marque.Length > 60 ? marque[..60] : marque;
            if (V("categorie") is { Length: > 0 } cn)
            {
                var cat = categories.FirstOrDefault(c => c.Nom.Equals(cn, StringComparison.OrdinalIgnoreCase) || c.Slug.Equals(cn, StringComparison.OrdinalIgnoreCase));
                if (cat is null) erreurLigne.Add($"catégorie « {cn} » inconnue"); else p.CategorieId = cat.Id;
            }
            if (V("prix") is { Length: > 0 } px)
            {
                if (Tableur.EssayerDecimal(px, out var prix) && prix is > 0 and <= 1_000_000) p.Prix = Math.Round(prix, 2);
                else erreurLigne.Add($"prix « {px} » invalide");
            }
            if (l.ContainsKey("prixpromo"))
            {
                var pp = V("prixpromo");
                if (pp.Length == 0 || pp == "-") { p.PrixPromo = null; p.PromoDebut = null; p.PromoFin = null; }
                else if (Tableur.EssayerDecimal(pp, out var promo) && promo > 0 && promo < p.Prix) p.PrixPromo = Math.Round(promo, 2);
                else erreurLigne.Add($"prix promo « {pp} » invalide (doit être inférieur au prix)");
            }
            if (V("finpromo") is { Length: > 0 } fp)
            {
                if (DateTime.TryParse(fp, new System.Globalization.CultureInfo("fr-FR"), System.Globalization.DateTimeStyles.None, out var fin))
                    p.PromoFin = DateTime.SpecifyKind(fin.Date.AddDays(1), DateTimeKind.Local).ToUniversalTime();
                else erreurLigne.Add($"date de fin « {fp} » invalide (jj/mm/aaaa)");
            }
            if (V("stock") is { Length: > 0 } st)
            {
                if (int.TryParse(st, out var s) && s is >= 0 and <= 100_000) stockVoulu = s;
                else erreurLigne.Add($"stock « {st} » invalide");
            }
            if (V("seuilalerte") is { Length: > 0 } se)
            {
                if (int.TryParse(se, out var s) && s is >= 0 and <= 10_000) p.SeuilAlerte = s;
                else erreurLigne.Add($"seuil « {se} » invalide");
            }
            if (V("actif") is { Length: > 0 } ac)
            {
                var actif = Oui(ac);
                if (actif && p.ImageUrl is null) erreurLigne.Add("ne peut pas être activé sans photo");
                else p.Actif = actif;
            }
            if (V("vedette") is { Length: > 0 } ve) p.EnVedette = Oui(ve);
            if (V("description") is { Length: > 0 } de) p.Description = de.Length > 2000 ? de[..2000] : de;
            if (V("caracteristiques") is { Length: > 0 } ca) p.Caracteristiques = ca.Length > 1000 ? ca[..1000] : ca;

            if (p.PrixPromo is { } promoActuelle && promoActuelle >= p.Prix) erreurLigne.Add("le prix promo doit rester inférieur au prix");
            if (erreurLigne.Count > 0)
            {
                erreurs.Add($"Ligne {n} ({reference}) : {string.Join(", ", erreurLigne)} ; ligne ignorée.");
                if (!nouveau) _db.Entry(p).Reload();
                continue;
            }
            if (nouveau)
            {
                _db.Produits.Add(p);
                existants[reference] = p;
                crees++;
            }
            else if (_db.Entry(p).Properties.Any(x => x.IsModified) || stockVoulu != p.Stock) maj++;
            else inchanges++;
            await _stock.FixerAsync(p, stockVoulu, MotifStock.Import, $"Import « {Path.GetFileName(fichier.FileName)} »");
        }

        await _db.SaveChangesAsync();
        await _journal.AjouterAsync("Import de produits", Path.GetFileName(fichier.FileName), $"{maj} mis à jour, {crees} créé(s), {erreurs.Count} erreur(s)");
        ViewBag.Rapport = (maj, crees, inchanges, erreurs);
        return View();
    }

    private static bool Oui(string v) => v.Trim().ToLowerInvariant() is "oui" or "o" or "1" or "true" or "vrai" or "x" or "yes";

    private async Task<ProduitFormViewModel> AvecCategoriesAsync(ProduitFormViewModel vm)
    {
        vm.Categories = (await _db.Categories.OrderBy(c => c.Ordre).ThenBy(c => c.Nom).ToListAsync())
            .Select(c => new SelectListItem(c.Nom, c.Id.ToString(), c.Id == vm.CategorieId));
        return vm;
    }

    /// <summary>Copie explicite des champs autorisés : le ViewModel évite le sur-postage (over-posting). Le stock passe par le service de stock.</summary>
    private static void Appliquer(ProduitFormViewModel vm, Produit p)
    {
        p.Nom = vm.Nom.Trim();
        p.Reference = vm.Reference.Trim().ToUpperInvariant();
        p.Marque = vm.Marque?.Trim() ?? "";
        p.Description = vm.Description?.Trim() ?? "";
        p.Prix = vm.Prix;
        p.SeuilAlerte = vm.SeuilAlerte;
        p.PrixPromo = vm.PrixPromo;
        p.PromoDebut = vm.PrixPromo is null || vm.PromoDebut is null ? null : DateTime.SpecifyKind(vm.PromoDebut.Value.Date, DateTimeKind.Local).ToUniversalTime();
        p.PromoFin = vm.PrixPromo is null || vm.PromoFin is null ? null : DateTime.SpecifyKind(vm.PromoFin.Value.Date.AddDays(1), DateTimeKind.Local).ToUniversalTime();
        p.CategorieId = vm.CategorieId;
        p.Caracteristiques = vm.Caracteristiques?.Trim() ?? "";
        p.Actif = vm.Actif;
        p.EnVedette = vm.EnVedette;
        p.TypeComposant = vm.TypeComposant;
        p.Socket = string.IsNullOrWhiteSpace(vm.Socket) ? null : vm.Socket.Trim();
        p.TypeMemoire = string.IsNullOrWhiteSpace(vm.TypeMemoire) ? null : vm.TypeMemoire.Trim().ToUpperInvariant();
        p.FormatCarte = string.IsNullOrWhiteSpace(vm.FormatCarte) ? null : vm.FormatCarte.Trim();
        p.FormatsSupportes = string.IsNullOrWhiteSpace(vm.FormatsSupportes) ? null : vm.FormatsSupportes.Replace(" ", "");
        p.ConsommationW = vm.ConsommationW;
        p.PuissanceW = vm.PuissanceW;
    }
}
