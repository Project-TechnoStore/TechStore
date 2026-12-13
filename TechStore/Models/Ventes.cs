using System.ComponentModel.DataAnnotations;

namespace TechStore.Models;

/// <summary>Panier : rattaché à un client, ou à une clé anonyme pour le visiteur (FK facultative).</summary>
public class Panier
{
    public int Id { get; set; }
    public string? UtilisateurId { get; set; }
    public Utilisateur? Utilisateur { get; set; }

    /// <summary>Clé du cookie pour un panier invité.</summary>
    [StringLength(64)]
    public string? CleAnonyme { get; set; }

    public DateTime DateMaj { get; set; } = DateTime.UtcNow;

    public ICollection<LignePanier> Lignes { get; set; } = new List<LignePanier>();

    /// <summary>Code promo saisi dans le panier (revérifié à la commande).</summary>
    [StringLength(30)]
    public string? CodePromo { get; set; }

    public decimal Total => Lignes.Sum(l => (l.Produit?.PrixActuel ?? 0) * l.Quantite);
    public int NombreArticles => Lignes.Sum(l => l.Quantite);
}

public class LignePanier
{
    public int Id { get; set; }
    public int PanierId { get; set; }
    public Panier? Panier { get; set; }
    public int ProduitId { get; set; }
    public Produit? Produit { get; set; }

    /// <summary>RG02 — quantité strictement positive.</summary>
    [Range(1, 99)]
    public int Quantite { get; set; }
}

public class Commande
{
    public int Id { get; set; }

    [StringLength(20)]
    public string Numero { get; set; } = string.Empty;

    public string UtilisateurId { get; set; } = string.Empty;
    public Utilisateur? Utilisateur { get; set; }

    public DateTime Date { get; set; } = DateTime.UtcNow;
    public decimal Total { get; set; }
    public decimal FraisLivraison { get; set; }

    /// <summary>Code promo utilisé et remise accordée (déjà déduite du total).</summary>
    [StringLength(30)] public string? CodePromo { get; set; }
    public decimal Remise { get; set; }

    /// <summary>Suivi de l'expédition.</summary>
    [StringLength(60)] public string? Transporteur { get; set; }
    [StringLength(60)] public string? NumeroSuivi { get; set; }
    public DateTime? DateExpedition { get; set; }

    public ICollection<NoteCommande> Notes { get; set; } = new List<NoteCommande>();

    public StatutCommande Statut { get; set; } = StatutCommande.Confirmee;

    /// <summary>Adresse de livraison figée au moment de la commande.</summary>
    [StringLength(120)] public string NomLivraison { get; set; } = string.Empty;
    [StringLength(200)] public string AdresseLivraison { get; set; } = string.Empty;
    [StringLength(60)] public string VilleLivraison { get; set; } = string.Empty;
    [StringLength(20)] public string TelephoneLivraison { get; set; } = string.Empty;

    /// <summary>RG06 — le stock n'est réintégré qu'une seule fois.</summary>
    public bool StockReintegre { get; set; }

    public ICollection<LigneCommande> Lignes { get; set; } = new List<LigneCommande>();
    public Paiement? Paiement { get; set; }

    public bool PeutEtreAnnulee => Statut is StatutCommande.Confirmee or StatutCommande.EnPreparation or StatutCommande.AttentePaiement;
}

public class LigneCommande
{
    public int Id { get; set; }
    public int CommandeId { get; set; }
    public Commande? Commande { get; set; }
    public int ProduitId { get; set; }
    public Produit? Produit { get; set; }

    /// <summary>Nom figé pour l'historique et la facture.</summary>
    [StringLength(120)]
    public string NomProduit { get; set; } = string.Empty;

    public int Quantite { get; set; }

    /// <summary>RG03 — prix unitaire figé au moment de l'achat.</summary>
    public decimal PrixUnitaire { get; set; }

    public decimal SousTotal => PrixUnitaire * Quantite;
}

public class Paiement
{
    public int Id { get; set; }
    public int CommandeId { get; set; }
    public Commande? Commande { get; set; }
    public ModePaiement Mode { get; set; }
    public StatutPaiement Statut { get; set; }

    /// <summary>Référence interne. Aucune donnée de carte n'est jamais stockée : la saisie se fait chez Stripe.</summary>
    [StringLength(40)]
    public string Reference { get; set; } = string.Empty;

    public DateTime Date { get; set; } = DateTime.UtcNow;

    /// <summary>Session Stripe Checkout (cs_…) liée à la commande.</summary>
    [StringLength(100)]
    public string? StripeSessionId { get; set; }

    /// <summary>Paiement Stripe (pi_…), nécessaire pour rembourser.</summary>
    [StringLength(100)]
    public string? StripePaymentIntentId { get; set; }

    public ICollection<TransactionPaiement> Transactions { get; set; } = new List<TransactionPaiement>();
}

/// <summary>Historique des opérations de paiement (journal en ajout seul, consulté par l'administrateur).</summary>
public class TransactionPaiement
{
    public int Id { get; set; }
    public int PaiementId { get; set; }
    public Paiement? Paiement { get; set; }

    public TypeTransaction Type { get; set; }
    public decimal Montant { get; set; }

    [StringLength(3)]
    public string Devise { get; set; } = "MAD";

    /// <summary>Identifiant Stripe de l'objet concerné (cs_…, pi_…, re_…).</summary>
    [StringLength(100)]
    public string? ReferenceStripe { get; set; }

    /// <summary>Identifiant de l'événement webhook (evt_…) : unique, empêche de traiter deux fois le même événement.</summary>
    [StringLength(100)]
    public string? EvenementStripeId { get; set; }

    [StringLength(200)]
    public string? Detail { get; set; }

    /// <summary>« client », « admin », « webhook » ou « système ».</summary>
    [StringLength(20)]
    public string Origine { get; set; } = "système";

    public DateTime Date { get; set; } = DateTime.UtcNow;
}

public class ConfigurationPC
{
    public int Id { get; set; }
    public string UtilisateurId { get; set; } = string.Empty;
    public Utilisateur? Utilisateur { get; set; }

    [StringLength(80)]
    public string Nom { get; set; } = "Ma configuration";

    public DateTime DateCreation { get; set; } = DateTime.UtcNow;
    public ICollection<LigneConfiguration> Lignes { get; set; } = new List<LigneConfiguration>();
}

public class LigneConfiguration
{
    public int Id { get; set; }
    public int ConfigurationPCId { get; set; }
    public ConfigurationPC? Configuration { get; set; }
    public int ProduitId { get; set; }
    public Produit? Produit { get; set; }
    public int Quantite { get; set; } = 1;
}
