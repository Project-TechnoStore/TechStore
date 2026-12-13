using Microsoft.AspNetCore.Identity;

namespace TechStore.Models;

/// <summary>
/// Utilisateur (Visiteur inscrit → Client, ou Administrateur).
/// Hérite d'IdentityUser : e-mail unique et mot de passe haché sont gérés par ASP.NET Core Identity (RG01).
/// </summary>
public class Utilisateur : IdentityUser
{
    public string NomComplet { get; set; } = string.Empty;
    public string? Ville { get; set; }
    public DateTime DateInscription { get; set; } = DateTime.UtcNow;

    // Préférences de notification (l'avancement des commandes est toujours envoyé)
    public bool NotifPromotions { get; set; } = true;
    public bool NotifAlertes { get; set; } = true;
    public bool NotifNouveautes { get; set; } = true;

    public ICollection<Commande> Commandes { get; set; } = new List<Commande>();
    public ICollection<ConfigurationPC> Configurations { get; set; } = new List<ConfigurationPC>();
}
