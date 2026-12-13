using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TechStore.Data;
using TechStore.Models;
using TechStore.Services;

namespace TechStore.Controllers;

public record PointVente(string Libelle, decimal Montant, int Commandes);
public record VenteProduit(string Nom, int Quantite, decimal Montant);

public class StatistiquesViewModel
{
    public string Periode { get; set; } = "30j";
    public string LibellePeriode { get; set; } = "";
    public string Granularite { get; set; } = "jour";
    public decimal ChiffreAffaires { get; set; }
    public decimal ChiffreAffairesPrecedent { get; set; }
    public int Commandes { get; set; }
    public int CommandesPrecedent { get; set; }
    public decimal PanierMoyen { get; set; }
    public decimal PanierMoyenPrecedent { get; set; }
    public int Annulees { get; set; }
    public int TotalCommandes { get; set; }
    public decimal Remises { get; set; }
    public List<PointVente> Serie { get; set; } = new();
    public List<VenteProduit> TopProduits { get; set; } = new();
    public List<VenteProduit> ParCategorie { get; set; } = new();

    public static decimal? Evolution(decimal actuel, decimal precedent) =>
        precedent == 0 ? null : Math.Round((actuel - precedent) / precedent * 100, 1);
}

/// <summary>Statistiques de ventes par période et export Excel.</summary>
[Authorize(Roles = Roles.Administrateur)]
public class AdminStatistiquesController : Controller
{
    private static readonly CultureInfo Fr = new("fr-FR");
    private readonly TechStoreDbContext _db;
    private readonly IJournalService _journal;

    public AdminStatistiquesController(TechStoreDbContext db, IJournalService journal)
    {
        _db = db;
        _journal = journal;
    }

    /// <summary>Bornes de la période (heure locale du serveur, convertie en UTC pour la requête).</summary>
    private static (DateTime Debut, DateTime Fin, string Libelle, string Granularite) Bornes(string periode)
    {
        var aujourdhui = DateTime.Now.Date;
        return periode switch
        {
            "7j" => (aujourdhui.AddDays(-6), aujourdhui.AddDays(1), "7 derniers jours", "jour"),
            "90j" => (aujourdhui.AddDays(-89), aujourdhui.AddDays(1), "90 derniers jours", "semaine"),
            "12m" => (new DateTime(aujourdhui.Year, aujourdhui.Month, 1).AddMonths(-11), aujourdhui.AddDays(1), "12 derniers mois", "mois"),
            _ => (aujourdhui.AddDays(-29), aujourdhui.AddDays(1), "30 derniers jours", "jour"),
        };
    }

    /// <summary>Commandes payées (paiement accepté, non annulées) : même définition que le tableau de bord.</summary>
    private IQueryable<Commande> Payees(DateTime debutLocal, DateTime finLocal)
    {
        var d = debutLocal.ToUniversalTime();
        var f = finLocal.ToUniversalTime();
        return _db.Commandes.AsNoTracking()
            .Where(c => c.Date >= d && c.Date < f && c.Statut != StatutCommande.Annulee && c.Paiement!.Statut == StatutPaiement.Accepte);
    }

    public async Task<IActionResult> Index(string periode = "30j")
    {
        if (periode is not ("7j" or "30j" or "90j" or "12m")) periode = "30j";
        var (debut, fin, libelle, gran) = Bornes(periode);
        var duree = fin - debut;

        var commandes = await Payees(debut, fin).Include(c => c.Lignes).ThenInclude(l => l.Produit).ThenInclude(p => p!.Categorie).ToListAsync();
        var precedentes = await Payees(debut - duree, debut).Select(c => c.Total).ToListAsync();
        var du = debut.ToUniversalTime(); var fu = fin.ToUniversalTime();
        var toutes = await _db.Commandes.Where(c => c.Date >= du && c.Date < fu).GroupBy(c => c.Statut == StatutCommande.Annulee)
            .Select(g => new { Annulee = g.Key, N = g.Count() }).ToListAsync();

        var vm = new StatistiquesViewModel
        {
            Periode = periode,
            LibellePeriode = libelle,
            Granularite = gran,
            ChiffreAffaires = commandes.Sum(c => c.Total),
            Commandes = commandes.Count,
            PanierMoyen = commandes.Count == 0 ? 0 : commandes.Average(c => c.Total),
            ChiffreAffairesPrecedent = precedentes.Sum(),
            CommandesPrecedent = precedentes.Count,
            PanierMoyenPrecedent = precedentes.Count == 0 ? 0 : precedentes.Average(),
            Annulees = toutes.Where(x => x.Annulee).Sum(x => x.N),
            TotalCommandes = toutes.Sum(x => x.N),
            Remises = commandes.Sum(c => c.Remise),
            Serie = Serie(commandes, debut, fin, gran),
            TopProduits = commandes.SelectMany(c => c.Lignes).GroupBy(l => l.NomProduit)
                .Select(g => new VenteProduit(g.Key, g.Sum(l => l.Quantite), g.Sum(l => l.SousTotal)))
                .OrderByDescending(v => v.Montant).Take(10).ToList(),
            ParCategorie = commandes.SelectMany(c => c.Lignes).GroupBy(l => l.Produit?.Categorie?.Nom ?? "Autre")
                .Select(g => new VenteProduit(g.Key, g.Sum(l => l.Quantite), g.Sum(l => l.SousTotal)))
                .OrderByDescending(v => v.Montant).ToList()
        };
        return View(vm);
    }

    private static List<PointVente> Serie(List<Commande> commandes, DateTime debut, DateTime fin, string gran)
    {
        var points = new List<PointVente>();
        for (var d = debut; d < fin;)
        {
            var suivant = gran switch { "mois" => d.AddMonths(1), "semaine" => d.AddDays(7), _ => d.AddDays(1) };
            if (suivant > fin) suivant = fin;
            var dans = commandes.Where(c => c.Date.ToLocalTime() >= d && c.Date.ToLocalTime() < suivant).ToList();
            var libelle = gran switch
            {
                "mois" => d.ToString("MMM yy", Fr),
                "semaine" => "Sem. " + d.ToString("dd/MM", Fr),
                _ => d.ToString("dd MMM", Fr)
            };
            points.Add(new PointVente(libelle, dans.Sum(c => c.Total), dans.Count));
            d = suivant;
        }
        return points;
    }

    /// <summary>Export Excel des ventes de la période : commandes, produits vendus et série temporelle.</summary>
    [HttpGet]
    public async Task<IActionResult> Export(string periode = "30j")
    {
        if (periode is not ("7j" or "30j" or "90j" or "12m")) periode = "30j";
        var (debut, fin, libelle, gran) = Bornes(periode);
        var du = debut.ToUniversalTime(); var fu = fin.ToUniversalTime();
        var toutes = await _db.Commandes.AsNoTracking().Include(c => c.Utilisateur).Include(c => c.Paiement)
            .Include(c => c.Lignes).ThenInclude(l => l.Produit).ThenInclude(p => p!.Categorie)
            .Where(c => c.Date >= du && c.Date < fu).OrderBy(c => c.Date).ToListAsync();
        var payees = toutes.Where(c => c.Statut != StatutCommande.Annulee && c.Paiement?.Statut == StatutPaiement.Accepte).ToList();

        var fichier = Tableur.Classeur(
            new FeuilleExcel("Commandes",
                new[] { "Numéro", "Date", "Client", "Ville", "Statut", "Mode de paiement", "Paiement", "Articles", "Sous-total", "Code promo", "Remise", "Livraison", "Total" },
                toutes.Select(c => new object?[]
                {
                    c.Numero, c.Date.ToLocalTime(), c.Utilisateur?.NomComplet, c.VilleLivraison, c.Statut.Libelle(), c.Paiement?.Mode.Libelle(),
                    c.Paiement?.Statut.Libelle(), c.Lignes.Sum(l => l.Quantite), c.Lignes.Sum(l => l.SousTotal), c.CodePromo, c.Remise, c.FraisLivraison, c.Total
                }),
                new[] { FormatColonne.Texte, FormatColonne.Date, FormatColonne.Texte, FormatColonne.Texte, FormatColonne.Texte, FormatColonne.Texte, FormatColonne.Texte,
                        FormatColonne.Entier, FormatColonne.Mad, FormatColonne.Texte, FormatColonne.Mad, FormatColonne.Mad, FormatColonne.Mad }),
            new FeuilleExcel("Produits vendus (payés)",
                new[] { "Produit", "Référence", "Catégorie", "Quantité", "Chiffre d'affaires" },
                payees.SelectMany(c => c.Lignes).GroupBy(l => l.ProduitId)
                    .Select(g => new object?[] { g.First().NomProduit, g.First().Produit?.Reference, g.First().Produit?.Categorie?.Nom, g.Sum(l => l.Quantite), g.Sum(l => l.SousTotal) })
                    .OrderByDescending(r => (decimal)r[4]!),
                new[] { FormatColonne.Texte, FormatColonne.Texte, FormatColonne.Texte, FormatColonne.Entier, FormatColonne.Mad }),
            new FeuilleExcel("Évolution",
                new[] { gran == "mois" ? "Mois" : gran == "semaine" ? "Semaine" : "Jour", "Commandes payées", "Chiffre d'affaires" },
                Serie(payees, debut, fin, gran).Select(p => new object?[] { p.Libelle, p.Commandes, p.Montant }),
                new[] { FormatColonne.Texte, FormatColonne.Entier, FormatColonne.Mad }));

        await _journal.AjouterAsync("Export des ventes", libelle, $"{toutes.Count} commande(s)");
        return File(fichier, Tableur.TypeXlsx, $"techstore-ventes-{periode}-{DateTime.Now:yyyyMMdd}.xlsx");
    }
}
