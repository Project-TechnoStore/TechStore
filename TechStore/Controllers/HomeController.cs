using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TechStore.Data;
using TechStore.Services;

namespace TechStore.Controllers;

public class HomeController : Controller
{
    private readonly TechStoreDbContext _db;
    private readonly IContenuSite _contenu;
    public HomeController(TechStoreDbContext db, IContenuSite contenu) { _db = db; _contenu = contenu; }

    // Photo choisie à la main quand celle du produit phare se prête mal à une tuile (ex. étiquette technique),
    // avec le point de cadrage (object-position).
    private static readonly Dictionary<string, (string Reference, string Cadrage)> PhotosTuiles = new()
    {
        ["alimentations"] = ("PSU-COR-RM650E", "50% 30%"),
    };

    public async Task<IActionResult> Index()
    {
        var refs = PhotosTuiles.Values.Select(v => v.Reference).ToList();
        var choisies = await _db.Produits.AsNoTracking().Where(p => refs.Contains(p.Reference) && p.ImageUrl != null)
            .ToDictionaryAsync(p => p.Reference, p => p.ImageUrl!);
        ViewBag.PhotosTuiles = PhotosTuiles.Where(kv => choisies.ContainsKey(kv.Value.Reference))
            .ToDictionary(kv => kv.Key, kv => (Url: choisies[kv.Value.Reference], kv.Value.Cadrage));
        ViewBag.Contenu = await _contenu.LireAsync();
        ViewBag.Categories = await _db.Categories.AsNoTracking()
            .OrderBy(c => c.Ordre).ThenBy(c => c.Nom)
            .Select(c => new
            {
                c.Nom, c.Slug, c.Icone, Perso = c.ImageUrl != null, Nombre = c.Produits.Count(p => p.Actif),
                // Photo choisie par l'administrateur, sinon photo réelle du produit mis en avant, puis du plus haut de gamme.
                Image = c.ImageUrl ?? c.Produits.Where(p => p.Actif && p.ImageUrl != null)
                    .OrderByDescending(p => p.EnVedette).ThenByDescending(p => p.Prix)
                    .Select(p => p.ImageUrl).FirstOrDefault()
            })
            .ToListAsync();
        var vedettes = await _db.Produits.AsNoTracking().Include(p => p.Categorie)
            .Where(p => p.Actif && p.Stock > 0)
            .OrderByDescending(p => p.EnVedette).ThenByDescending(p => p.Prix).Take(6).ToListAsync();
        ViewBag.NbProduits = await _db.Produits.CountAsync(p => p.Actif);
        return View(vedettes);
    }

    [HttpGet("confidentialite")] public IActionResult Confidentialite() => View();
    [HttpGet("cgv")] public IActionResult Cgv() => View();
    [HttpGet("licences")]
    public async Task<IActionResult> Licences() =>
        View(await _db.Produits.AsNoTracking().Where(p => p.Actif && p.ImageCredit != null)
            .OrderBy(p => p.Nom).Select(p => new ValueTuple<string, string, string?>(p.Marque + " " + p.Nom, p.ImageCredit!, p.ImageSource))
            .ToListAsync());

    [Route("Home/Statut/{code:int}"), IgnoreAntiforgeryToken]
    public IActionResult Statut(int code)
    {
        ViewBag.Code = code;
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        ViewBag.RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;
        return View();
    }
}
