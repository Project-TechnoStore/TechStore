using System.ComponentModel.DataAnnotations;
using TechStore;

namespace TechStore.Models;

/// <summary>Photo supplémentaire d'un produit (galerie). La photo principale reste <see cref="Produit.ImageUrl"/>.</summary>
public class PhotoProduit
{
    public int Id { get; set; }
    public int ProduitId { get; set; }
    public Produit? Produit { get; set; }

    [StringLength(300)] public string Url { get; set; } = string.Empty;
    [StringLength(400)] public string? Credit { get; set; }
    [StringLength(400)] public string? Source { get; set; }
    public int Ordre { get; set; }
}

public enum MotifStock
{
    Vente = 0,
    Annulation = 1,
    Correction = 2,
    Reception = 3,
    Import = 4
}

/// <summary>Historique des mouvements de stock (journal en ajout seul).</summary>
public class MouvementStock
{
    public int Id { get; set; }
    public int ProduitId { get; set; }
    public Produit? Produit { get; set; }

    /// <summary>Variation signée : négative pour une sortie, positive pour une entrée.</summary>
    public int Variation { get; set; }
    public int StockApres { get; set; }
    public MotifStock Motif { get; set; }

    [StringLength(200)] public string? Detail { get; set; }
    [StringLength(256)] public string Auteur { get; set; } = "système";
    public DateTime Date { get; set; } = DateTime.UtcNow;
}

/// <summary>Note interne sur une commande : visible seulement par l'équipe.</summary>
public class NoteCommande
{
    public int Id { get; set; }
    public int CommandeId { get; set; }
    public Commande? Commande { get; set; }

    [Required, StringLength(1000)] public string Texte { get; set; } = string.Empty;
    [StringLength(256)] public string Auteur { get; set; } = string.Empty;
    public DateTime Date { get; set; } = DateTime.UtcNow;
}

public enum TypeRemise
{
    Pourcentage = 0,
    Montant = 1
}

/// <summary>Code promo saisi par le client dans son panier.</summary>
public class CodePromo
{
    public int Id { get; set; }

    [Required, StringLength(30)] public string Code { get; set; } = string.Empty;
    public TypeRemise Type { get; set; }

    /// <summary>Pourcentage (1 à 90) ou montant en MAD.</summary>
    public decimal Valeur { get; set; }

    /// <summary>Sous-total minimum du panier pour que le code s'applique.</summary>
    public decimal MontantMinimum { get; set; }

    public DateTime? DateDebut { get; set; }
    public DateTime? DateFin { get; set; }
    public int? UtilisationsMax { get; set; }
    public int Utilisations { get; set; }
    public bool Actif { get; set; } = true;
    public DateTime DateCreation { get; set; } = DateTime.UtcNow;

    public decimal CalculerRemise(decimal sousTotal) =>
        Type == TypeRemise.Pourcentage ? Math.Round(sousTotal * Valeur / 100m, 2) : Math.Min(Valeur, sousTotal);

    /// <summary>Raison pour laquelle le code ne s'applique pas, ou null s'il est valable.</summary>
    public string? Refus(decimal sousTotal, DateTime maintenant)
    {
        if (!Actif) return $"Le code {Code} n'est plus actif.";
        if (DateDebut is { } d && d > maintenant) return $"Le code {Code} n'est pas encore valable.";
        if (DateFin is { } f && f <= maintenant) return $"Le code {Code} a expiré.";
        if (UtilisationsMax is { } m && Utilisations >= m) return $"Le code {Code} a atteint son nombre d'utilisations.";
        if (sousTotal < MontantMinimum) return $"Le code {Code} s'applique à partir de {MontantMinimum.Mad()} d'achat.";
        return null;
    }

    public string Libelle => Type == TypeRemise.Pourcentage ? $"-{Valeur:0.##} %" : $"-{Valeur.Mad()}";
}

/// <summary>Journal d'activité de l'administration (ajout seul).</summary>
public class JournalActivite
{
    public long Id { get; set; }
    public DateTime Date { get; set; } = DateTime.UtcNow;

    [StringLength(450)] public string? UtilisateurId { get; set; }
    [StringLength(256)] public string Auteur { get; set; } = "système";
    [StringLength(60)] public string Action { get; set; } = string.Empty;
    [StringLength(160)] public string? Cible { get; set; }
    [StringLength(500)] public string? Detail { get; set; }
}

/// <summary>Texte modifiable du site (accueil), sous forme clé / valeur.</summary>
public class ParametreSite
{
    [Key, StringLength(60)] public string Cle { get; set; } = string.Empty;
    [StringLength(400)] public string Valeur { get; set; } = string.Empty;
}
