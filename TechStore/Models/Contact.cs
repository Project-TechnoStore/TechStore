using System.ComponentModel.DataAnnotations;

namespace TechStore.Models;

public enum SujetContact
{
    [Display(Name = "Question sur une commande")] Commande = 0,
    [Display(Name = "Retour ou annulation")] Retour = 1,
    [Display(Name = "Question sur un produit")] Produit = 2,
    [Display(Name = "Mes données personnelles (accès, suppression)")] Donnees = 3,
    [Display(Name = "Autre demande")] Autre = 4
}

public enum StatutMessage
{
    Nouveau = 0,
    EnCours = 1,
    Traite = 2
}

/// <summary>Message envoyé depuis la page Contact (visiteur ou client), traité dans l'administration.</summary>
public class MessageContact
{
    public int Id { get; set; }
    [MaxLength(450)] public string? UtilisateurId { get; set; }
    public Utilisateur? Utilisateur { get; set; }
    [Required, MaxLength(120)] public string Nom { get; set; } = string.Empty;
    [Required, MaxLength(256)] public string Email { get; set; } = string.Empty;
    public SujetContact Sujet { get; set; }
    public int? CommandeId { get; set; }
    public Commande? Commande { get; set; }
    [Required, MaxLength(2000)] public string Texte { get; set; } = string.Empty;
    public DateTime Date { get; set; } = DateTime.UtcNow;
    public StatutMessage Statut { get; set; }
    [MaxLength(4000)] public string? Reponse { get; set; }
    public DateTime? DateReponse { get; set; }
    [MaxLength(256)] public string? ReponduPar { get; set; }
}
