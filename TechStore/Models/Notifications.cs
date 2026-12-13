using System.ComponentModel.DataAnnotations;

namespace TechStore.Models;

/// <summary>Famille d'une notification : sert au filtre, à l'icône et aux préférences du destinataire.</summary>
public enum CategorieNotification
{
    // Client
    Commande = 0,     // avancement de ses commandes, paiement, livraison, remboursement (toujours envoyé)
    Promotion = 1,    // nouveaux codes promo (préférence « Promotions »)
    Alerte = 2,       // produits suivis : retour en stock, baisse de prix (préférence « Alertes produits »)
    Message = 3,      // réponse du service client à un message de contact (toujours envoyé)
    // Administrateur
    Vente = 10,       // nouvelle commande, paiement reçu ou refusé, annulation par un client
    Stock = 11,       // stock faible, rupture
    Client = 12,      // nouveau client inscrit
    Securite = 13,    // nouvel administrateur, compte suspendu ou réactivé
    Contact = 14      // nouveau message reçu depuis la page Contact
}

/// <summary>Une notification destinée à un utilisateur précis (un exemplaire par destinataire : l'état « lu » est personnel).</summary>
public class Notification
{
    public long Id { get; set; }
    [Required, MaxLength(450)] public string UtilisateurId { get; set; } = string.Empty;
    public Utilisateur? Utilisateur { get; set; }
    public CategorieNotification Categorie { get; set; }
    [Required, MaxLength(120)] public string Titre { get; set; } = string.Empty;
    [MaxLength(400)] public string Message { get; set; } = string.Empty;
    /// <summary>Adresse locale ouverte au clic (jamais une adresse externe).</summary>
    [MaxLength(300)] public string? Lien { get; set; }
    [MaxLength(40)] public string Icone { get; set; } = "bell";
    public DateTime Date { get; set; } = DateTime.UtcNow;
    public bool Lue { get; set; }
}

public enum TypeAlerte
{
    RetourStock = 0,
    BaissePrix = 1
}

/// <summary>Produit suivi par un client : prévenu une seule fois, puis l'alerte est close.</summary>
public class AlerteProduit
{
    public int Id { get; set; }
    [Required, MaxLength(450)] public string UtilisateurId { get; set; } = string.Empty;
    public int ProduitId { get; set; }
    public Produit? Produit { get; set; }
    public TypeAlerte Type { get; set; }
    /// <summary>Baisse de prix : prix effectif au moment du suivi.</summary>
    public decimal? PrixReference { get; set; }
    public DateTime Date { get; set; } = DateTime.UtcNow;
    public DateTime? DateDeclenchement { get; set; }
}

/// <summary>Visiteur abonné à la lettre des nouveautés (double confirmation, désinscription en un clic).</summary>
public class AbonneNewsletter
{
    public int Id { get; set; }
    [Required, MaxLength(256), EmailAddress] public string Email { get; set; } = string.Empty;
    [Required, MaxLength(64)] public string Jeton { get; set; } = string.Empty;
    public bool Confirme { get; set; }
    public DateTime DateInscription { get; set; } = DateTime.UtcNow;
    public DateTime? DateConfirmation { get; set; }
    public DateTime? DernierEnvoi { get; set; }
}
