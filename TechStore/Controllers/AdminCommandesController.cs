using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TechStore.Data;
using TechStore.Models;
using TechStore.Services;

namespace TechStore.Controllers;

/// <summary>F08 — traitement des commandes : consultation et mise à jour du statut (RG06).</summary>
[Authorize(Roles = Roles.Administrateur)]
public class AdminCommandesController : Controller
{
    private readonly TechStoreDbContext _db;
    private readonly ICommandeService _commandes;
    private readonly IPaiementStripeService _stripe;
    private readonly IJournalService _journal;

    public static readonly string[] Transporteurs = { "Amana (Poste Maroc)", "CTM Messagerie", "Aramex", "DHL Express", "Livreur TechStore", "Autre" };

    public AdminCommandesController(TechStoreDbContext db, ICommandeService commandes, IPaiementStripeService stripe, IJournalService journal)
    {
        _journal = journal;
        _db = db;
        _commandes = commandes;
        _stripe = stripe;
    }

    public async Task<IActionResult> Index(StatutCommande? statut, string? q)
    {
        var requete = _db.Commandes.AsNoTracking().Include(c => c.Utilisateur).Include(c => c.Paiement).Include(c => c.Lignes).AsQueryable();
        if (statut is not null) requete = requete.Where(c => c.Statut == statut);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var t = q.Trim();
            requete = requete.Where(c => c.Numero.Contains(t) || c.NomLivraison.Contains(t) || c.Utilisateur!.Email!.Contains(t) || c.VilleLivraison.Contains(t));
        }
        ViewBag.Statut = statut;
        ViewBag.Q = q;
        ViewBag.Compteurs = await _db.Commandes.GroupBy(c => c.Statut).Select(g => new { g.Key, N = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.N);
        return View(await requete.OrderByDescending(c => c.Date).ToListAsync());
    }

    [HttpPost]
    public async Task<IActionResult> Statut(int id, StatutCommande nouveau, string? returnUrl = null)
    {
        var r = await _commandes.ChangerStatutAsync(id, nouveau);
        if (r.Succes) await _journal.AjouterAsync("Statut de commande", await Numero(id), nouveau.Libelle());
        TempData[r.Succes ? "Succes" : "Erreur"] = r.Message;
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Remboursement par carte (Stripe). Commande pas encore expédiée : annulation + remboursement + stock réintégré.
    /// Commande expédiée ou livrée : remboursement seul (la marchandise est chez le client).
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Rembourser(int id)
    {
        var c = await _db.Commandes.Include(x => x.Paiement).Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id);
        if (c is null) return NotFound();
        var r = c.PeutEtreAnnulee
            ? await _commandes.ChangerStatutAsync(id, StatutCommande.Annulee)
            : await _stripe.RembourserAsync(c, "admin", HttpContext.RequestAborted);
        if (r.Succes) await _journal.AjouterAsync("Remboursement", c.Numero, r.Message);
        TempData[r.Succes ? "Succes" : "Erreur"] = r.Message;
        return RedirectToAction("Details", "Commande", new { id });
    }

    private Task<string?> Numero(int id) => _db.Commandes.Where(c => c.Id == id).Select(c => c.Numero).FirstOrDefaultAsync();

    /// <summary>Transporteur et numéro de suivi, visibles par le client sur sa commande.</summary>
    [HttpPost]
    public async Task<IActionResult> Suivi(int id, string? transporteur, string? numeroSuivi)
    {
        var c = await _db.Commandes.FindAsync(id);
        if (c is null) return NotFound();
        transporteur = transporteur?.Trim();
        numeroSuivi = numeroSuivi?.Trim();
        if (transporteur is { Length: > 0 } && !Transporteurs.Contains(transporteur)) { TempData["Erreur"] = "Transporteur inconnu."; return RedirectToAction("Details", "Commande", new { id }); }
        if (numeroSuivi is { Length: > 60 }) numeroSuivi = numeroSuivi[..60];
        c.Transporteur = string.IsNullOrEmpty(transporteur) ? null : transporteur;
        c.NumeroSuivi = string.IsNullOrEmpty(numeroSuivi) ? null : numeroSuivi;
        await _db.SaveChangesAsync();
        await _journal.AjouterAsync("Suivi d'expédition", c.Numero, $"{c.Transporteur ?? "—"} {c.NumeroSuivi}");
        TempData["Succes"] = "Suivi d'expédition enregistré.";
        return RedirectToAction("Details", "Commande", new { id });
    }

    /// <summary>Note interne : jamais affichée au client.</summary>
    [HttpPost]
    public async Task<IActionResult> Note(int id, string? texte)
    {
        var c = await _db.Commandes.FindAsync(id);
        if (c is null) return NotFound();
        texte = texte?.Trim();
        if (string.IsNullOrEmpty(texte)) { TempData["Erreur"] = "La note est vide."; return RedirectToAction("Details", "Commande", new { id }); }
        if (texte.Length > 1000) texte = texte[..1000];
        _db.NotesCommande.Add(new NoteCommande { CommandeId = id, Texte = texte, Auteur = User.Identity?.Name ?? "admin" });
        await _db.SaveChangesAsync();
        await _journal.AjouterAsync("Note interne ajoutée", c.Numero, texte.Length > 80 ? texte[..80] + "…" : texte);
        TempData["Succes"] = "Note ajoutée.";
        return RedirectToAction("Details", "Commande", new { id }, "notes");
    }

    /// <summary>Export Excel de la liste filtrée.</summary>
    [HttpGet]
    public async Task<IActionResult> Export(StatutCommande? statut)
    {
        var q = _db.Commandes.AsNoTracking().Include(c => c.Utilisateur).Include(c => c.Paiement).Include(c => c.Lignes).AsQueryable();
        if (statut is not null) q = q.Where(c => c.Statut == statut);
        var liste = await q.OrderByDescending(c => c.Date).ToListAsync();
        var fichier = Tableur.Classeur(new FeuilleExcel("Commandes",
            new[] { "Numéro", "Date", "Client", "E-mail", "Ville", "Articles", "Sous-total", "Code promo", "Remise", "Livraison", "Total", "Paiement", "Statut paiement", "Statut", "Transporteur", "N° de suivi" },
            liste.Select(c => new object?[]
            {
                c.Numero, c.Date.ToLocalTime(), c.Utilisateur?.NomComplet, c.Utilisateur?.Email, c.VilleLivraison, c.Lignes.Sum(l => l.Quantite), c.Lignes.Sum(l => l.SousTotal),
                c.CodePromo, c.Remise, c.FraisLivraison, c.Total, c.Paiement?.Mode.Libelle(), c.Paiement?.Statut.Libelle(), c.Statut.Libelle(), c.Transporteur, c.NumeroSuivi
            }),
            new[] { FormatColonne.Texte, FormatColonne.Date, FormatColonne.Texte, FormatColonne.Texte, FormatColonne.Texte, FormatColonne.Entier, FormatColonne.Mad,
                    FormatColonne.Texte, FormatColonne.Mad, FormatColonne.Mad, FormatColonne.Mad }));
        await _journal.AjouterAsync("Export des commandes", statut?.Libelle() ?? "Toutes", $"{liste.Count} commande(s)");
        return File(fichier, Tableur.TypeXlsx, $"techstore-commandes-{DateTime.Now:yyyyMMdd}.xlsx");
    }

    /// <summary>Historique de toutes les opérations de paiement.</summary>
    [HttpGet]
    public async Task<IActionResult> Transactions(TypeTransaction? type)
    {
        var q = _db.TransactionsPaiement.AsNoTracking().Include(t => t.Paiement).ThenInclude(p => p!.Commande).AsQueryable();
        if (type is not null) q = q.Where(t => t.Type == type);
        ViewBag.Type = type;
        ViewBag.StripeActif = _stripe.Disponible;
        return View(await q.OrderByDescending(t => t.Date).Take(300).ToListAsync());
    }
}
