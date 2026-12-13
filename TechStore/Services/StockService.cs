using Microsoft.EntityFrameworkCore;
using TechStore.Data;
using TechStore.Models;

namespace TechStore.Services;

public class StockService : IStockService
{
    private readonly TechStoreDbContext _db;
    private readonly IHttpContextAccessor _http;

    public StockService(TechStoreDbContext db, IHttpContextAccessor http)
    {
        _db = db;
        _http = http;
    }

    /// <summary>
    /// Mise à jour conditionnelle (14.3) : UPDATE … SET Stock = Stock - @q WHERE Id = @id AND Stock >= @q.
    /// Deux commandes concurrentes ne peuvent pas consommer les mêmes unités : la seconde n'affecte aucune ligne.
    /// </summary>
    public async Task<bool> DecrementerAsync(int produitId, int quantite, string? detail = null)
    {
        var lignes = await _db.Produits
            .Where(p => p.Id == produitId && p.Actif && p.Stock >= quantite)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Stock, p => p.Stock - quantite));
        if (lignes != 1) return false;
        await TracerAsync(produitId, -quantite, MotifStock.Vente, detail);
        return true;
    }

    /// <summary>RG06 — réintègre le stock d'une commande annulée, une seule fois.</summary>
    public async Task ReintegrerAsync(Commande commande)
    {
        if (commande.StockReintegre) return;
        foreach (var l in commande.Lignes)
        {
            await _db.Produits.Where(p => p.Id == l.ProduitId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Stock, p => p.Stock + l.Quantite));
            await TracerAsync(l.ProduitId, l.Quantite, MotifStock.Annulation, $"Commande {commande.Numero} annulée");
        }
        commande.StockReintegre = true;
    }

    public async Task<bool> AjusterAsync(int produitId, int variation, MotifStock motif, string? detail = null)
    {
        if (variation == 0) return true;
        var lignes = await _db.Produits.Where(p => p.Id == produitId && p.Stock + variation >= 0)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Stock, p => p.Stock + variation));
        if (lignes != 1) return false;
        await TracerAsync(produitId, variation, motif, detail);
        await _db.SaveChangesAsync();
        return true;
    }

    public Task FixerAsync(Produit produit, int nouveauStock, MotifStock motif, string? detail = null)
    {
        var variation = nouveauStock - produit.Stock;
        if (variation == 0) return Task.CompletedTask;
        produit.Stock = nouveauStock;
        _db.MouvementsStock.Add(new MouvementStock
        {
            ProduitId = produit.Id, Produit = produit.Id == 0 ? produit : null, Variation = variation, StockApres = nouveauStock,
            Motif = motif, Detail = detail, Auteur = JournalService.AuteurCourant(_http), Date = DateTime.UtcNow
        });
        return Task.CompletedTask;   // enregistré avec le SaveChanges de l'appelant
    }

    private async Task TracerAsync(int produitId, int variation, MotifStock motif, string? detail)
    {
        var apres = await _db.Produits.Where(p => p.Id == produitId).Select(p => p.Stock).FirstAsync();
        _db.MouvementsStock.Add(new MouvementStock
        {
            ProduitId = produitId, Variation = variation, StockApres = apres, Motif = motif,
            Detail = detail?.Length > 200 ? detail[..200] : detail,
            Auteur = JournalService.AuteurCourant(_http), Date = DateTime.UtcNow
        });   // enregistré avec le SaveChanges de la transaction appelante
    }
}
