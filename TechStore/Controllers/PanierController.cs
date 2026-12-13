using Microsoft.AspNetCore.Mvc;
using TechStore.Services;

namespace TechStore.Controllers;

/// <summary>F05 — panier accessible au visiteur comme au client.</summary>
public class PanierController : Controller
{
    private readonly IPanierService _panier;
    private readonly IPromoService _promos;
    public PanierController(IPanierService panier, IPromoService promos) { _panier = panier; _promos = promos; }

    [HttpGet("panier")]
    public async Task<IActionResult> Index()
    {
        var panier = await _panier.ObtenirAsync();
        if (panier?.CodePromo is not null)
        {
            var e = await _promos.EvaluerAsync(panier.CodePromo, panier.Total);
            ViewBag.Remise = e.Remise;
            ViewBag.RefusPromo = e.Refus;
        }
        return View(panier);
    }

    [HttpPost, Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("auth")]
    public async Task<IActionResult> Code(string? code)
    {
        var r = await _panier.AppliquerCodeAsync(code);
        TempData[r.Succes ? "Succes" : "Erreur"] = r.Message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> RetirerCode()
    {
        await _panier.RetirerCodeAsync();
        TempData["Succes"] = "Code promo retiré.";
        return RedirectToAction(nameof(Index));
    }

    // POST /Panier/Ajouter/5
    [HttpPost]
    public async Task<IActionResult> Ajouter(int id, int quantite = 1, string? returnUrl = null)
    {
        var r = await _panier.AjouterAsync(id, quantite);
        if (Request.Headers.XRequestedWith == "fetch")
            return Json(new { r.Succes, r.Message, nombre = await _panier.CompterArticlesAsync() });

        TempData[r.Succes ? "Succes" : "Erreur"] = r.Message;
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Modifier(int id, int quantite)
    {
        var r = await _panier.ModifierQuantiteAsync(id, quantite);
        if (!r.Succes) TempData["Erreur"] = r.Message;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Retirer(int id)
    {
        await _panier.RetirerAsync(id);
        TempData["Succes"] = "Article retiré du panier.";
        return RedirectToAction(nameof(Index));
    }
}
