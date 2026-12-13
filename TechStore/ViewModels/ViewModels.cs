using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using TechStore.Models;
using TechStore.Services;

namespace TechStore.ViewModels;

// ───────────── Catalogue (F02, F03, F04) ─────────────
public class CatalogueViewModel
{
    // Critères (Model Binding depuis la query string)
    public string? Q { get; set; }
    public string? Categorie { get; set; }
    public decimal? PrixMin { get; set; }
    public decimal? PrixMax { get; set; }
    public bool EnStock { get; set; }
    public string Tri { get; set; } = "pertinence";

    // Résultats
    public IReadOnlyList<Produit> Produits { get; set; } = Array.Empty<Produit>();
    public IReadOnlyList<Categorie> Categories { get; set; } = Array.Empty<Categorie>();
    public Categorie? CategorieActive { get; set; }
    public int Total { get; set; }
    public decimal PrixPlafond { get; set; }
    public bool AFiltres => !string.IsNullOrWhiteSpace(Q) || Categorie is not null || PrixMin is not null || PrixMax is not null || EnStock;
}

public class ProduitDetailsViewModel
{
    public required Produit Produit { get; init; }
    public IReadOnlyList<Produit> Similaires { get; init; } = Array.Empty<Produit>();
}

public class ComparaisonViewModel
{
    public IReadOnlyList<Produit> Produits { get; set; } = Array.Empty<Produit>();
    public IReadOnlyList<string> Cles { get; set; } = Array.Empty<string>();
    public string? Erreur { get; set; }
}

// ───────────── Comptes (F01) ─────────────
public class ConnexionViewModel
{
    [Required(ErrorMessage = "L'adresse e-mail est obligatoire.")]
    [EmailAddress(ErrorMessage = "Adresse e-mail invalide.")]
    [Display(Name = "Adresse e-mail")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Le mot de passe est obligatoire.")]
    [DataType(DataType.Password)]
    [Display(Name = "Mot de passe")]
    public string MotDePasse { get; set; } = string.Empty;

    [Display(Name = "Rester connecté")]
    public bool SeSouvenir { get; set; }

    public string? ReturnUrl { get; set; }
}

public class InscriptionViewModel
{
    [Required(ErrorMessage = "Votre nom est obligatoire.")]
    [StringLength(80, MinimumLength = 2, ErrorMessage = "Entre 2 et 80 caractères.")]
    [Display(Name = "Nom complet")]
    public string NomComplet { get; set; } = string.Empty;

    [Required(ErrorMessage = "L'adresse e-mail est obligatoire.")]
    [EmailAddress(ErrorMessage = "Adresse e-mail invalide.")]
    [Display(Name = "Adresse e-mail")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Le mot de passe est obligatoire.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Au moins 8 caractères.")]
    [DataType(DataType.Password)]
    [Display(Name = "Mot de passe")]
    public string MotDePasse { get; set; } = string.Empty;

    [Required(ErrorMessage = "Confirmez le mot de passe.")]
    [Compare(nameof(MotDePasse), ErrorMessage = "Les mots de passe ne correspondent pas.")]
    [DataType(DataType.Password)]
    [Display(Name = "Confirmation")]
    public string Confirmation { get; set; } = string.Empty;

    [Range(typeof(bool), "true", "true", ErrorMessage = "Vous devez accepter les CGV et la politique de confidentialité.")]
    [Display(Name = "J'accepte les CGV et la politique de confidentialité")]
    public bool AccepteConditions { get; set; }

    public string? ReturnUrl { get; set; }
}

public class ProfilViewModel
{
    [Required(ErrorMessage = "Votre nom est obligatoire.")]
    [StringLength(80, MinimumLength = 2)]
    [Display(Name = "Nom complet")]
    public string NomComplet { get; set; } = string.Empty;

    [StringLength(60)]
    [Display(Name = "Ville (facultatif)")]
    public string? Ville { get; set; }

    public string Email { get; set; } = string.Empty;
    public DateTime DateInscription { get; set; }
    public int NombreCommandes { get; set; }
}

// ───────────── Commande (F05, F06) ─────────────
public class CheckoutViewModel
{
    [Required(ErrorMessage = "Le nom du destinataire est obligatoire.")]
    [StringLength(120)]
    [Display(Name = "Nom du destinataire")]
    public string NomComplet { get; set; } = string.Empty;

    [Required(ErrorMessage = "L'adresse est obligatoire.")]
    [StringLength(200, MinimumLength = 5, ErrorMessage = "Adresse trop courte.")]
    [Display(Name = "Adresse de livraison")]
    public string Adresse { get; set; } = string.Empty;

    [Required(ErrorMessage = "La ville est obligatoire.")]
    [StringLength(60)]
    [Display(Name = "Ville")]
    public string Ville { get; set; } = string.Empty;

    [Required(ErrorMessage = "Le téléphone est obligatoire pour la livraison.")]
    [RegularExpression(@"^(\+212|0)[5-7]\d{8}$", ErrorMessage = "Format attendu : 06XXXXXXXX ou +2126XXXXXXXX.")]
    [Display(Name = "Téléphone")]
    public string Telephone { get; set; } = string.Empty;

    [Display(Name = "Mode de paiement")]
    public ModePaiement ModePaiement { get; set; } = ModePaiement.ALaLivraison;



    public Panier? Panier { get; set; }
    public decimal SousTotal => Panier?.Total ?? 0;
    public decimal Remise { get; set; }
    public string? RefusPromo { get; set; }
    public decimal Frais => CommandeService.CalculerFrais(SousTotal - Remise);
}

// ───────────── Configurateur PC (F10) ─────────────
public class ConfigurateurViewModel
{
    public static readonly TypeComposant[] Emplacements =
    {
        TypeComposant.Processeur, TypeComposant.CarteMere, TypeComposant.Memoire, TypeComposant.CarteGraphique,
        TypeComposant.Stockage, TypeComposant.Alimentation, TypeComposant.Boitier
    };

    /// <summary>Sélection postée : clé = nom de l'emplacement, valeur = id produit.</summary>
    public Dictionary<string, int?> Selection { get; set; } = new();

    [StringLength(80)]
    public string Nom { get; set; } = "Ma configuration";

    public Dictionary<TypeComposant, IReadOnlyList<Produit>> Options { get; set; } = new();
    public Dictionary<TypeComposant, Produit?> Choisis { get; set; } = new();
    public ResultatCompatibilite? Resultat { get; set; }
    public decimal Total => Choisis.Values.Where(p => p is not null).Sum(p => p!.PrixActuel);
}

// ───────────── Administration (F07, F08, F09) ─────────────
public class ProduitFormViewModel : IValidatableObject
{
    /// <summary>Affichage seulement : jamais lu depuis le formulaire.</summary>
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever] public string? ImageUrl { get; set; }
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever] public string? ImageCredit { get; set; }

    public int Id { get; set; }

    [Required(ErrorMessage = "Le nom est obligatoire.")]
    [StringLength(120)]
    public string Nom { get; set; } = string.Empty;

    [Required(ErrorMessage = "La référence est obligatoire.")]
    [StringLength(30)]
    [RegularExpression(@"^[A-Z0-9\-]+$", ErrorMessage = "Majuscules, chiffres et tirets uniquement.")]
    [Display(Name = "Référence")]
    public string Reference { get; set; } = string.Empty;

    [StringLength(60)]
    public string Marque { get; set; } = string.Empty;

    [StringLength(2000)]
    public string Description { get; set; } = string.Empty;

    [Required, Range(0.01, 1_000_000, ErrorMessage = "Le prix doit être positif.")]
    [Display(Name = "Prix (MAD)")]
    public decimal Prix { get; set; }

    [Required, Range(0, 100_000, ErrorMessage = "Le stock est un entier supérieur ou égal à 0.")]
    public int Stock { get; set; }

    [Range(0, 10_000)]
    [Display(Name = "Seuil d'alerte de stock")]
    public int SeuilAlerte { get; set; } = 3;

    [Range(0.01, 1_000_000, ErrorMessage = "Le prix promotionnel doit être positif.")]
    [Display(Name = "Prix promotionnel (MAD)")]
    public decimal? PrixPromo { get; set; }

    [DataType(DataType.Date), Display(Name = "Promotion à partir du")]
    public DateTime? PromoDebut { get; set; }

    [DataType(DataType.Date), Display(Name = "Promotion jusqu'au (inclus)")]
    public DateTime? PromoFin { get; set; }

    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever] public List<PhotoProduit> Photos { get; set; } = new();

    public IEnumerable<ValidationResult> Validate(ValidationContext _)
    {
        if (PrixPromo is { } pp && pp >= Prix)
            yield return new("Le prix promotionnel doit être inférieur au prix normal.", new[] { nameof(PrixPromo) });
        if (PrixPromo is null && (PromoDebut is not null || PromoFin is not null))
            yield return new("Indiquez le prix promotionnel, ou videz les dates.", new[] { nameof(PrixPromo) });
        if (PromoDebut is { } d && PromoFin is { } f && f < d)
            yield return new("La fin de la promotion doit suivre son début.", new[] { nameof(PromoFin) });
    }

    [Required(ErrorMessage = "Choisissez une catégorie.")]
    [Display(Name = "Catégorie")]
    public int CategorieId { get; set; }

    [StringLength(1000)]
    [Display(Name = "Caractéristiques (Clé: valeur; …)")]
    public string Caracteristiques { get; set; } = string.Empty;

    public bool Actif { get; set; } = true;

    [Display(Name = "Mettre en vedette")]
    public bool EnVedette { get; set; }

    [Display(Name = "Type de composant")]
    public TypeComposant TypeComposant { get; set; }

    [StringLength(20)] public string? Socket { get; set; }
    [StringLength(10)] [Display(Name = "Type de mémoire")] public string? TypeMemoire { get; set; }
    [StringLength(10)] [Display(Name = "Format carte mère")] public string? FormatCarte { get; set; }
    [StringLength(40)] [Display(Name = "Formats supportés (boîtier)")] public string? FormatsSupportes { get; set; }
    [Range(0, 2000)] [Display(Name = "Consommation (W)")] public int? ConsommationW { get; set; }
    [Range(0, 3000)] [Display(Name = "Puissance (W)")] public int? PuissanceW { get; set; }

    public IEnumerable<SelectListItem> Categories { get; set; } = Enumerable.Empty<SelectListItem>();
}

public class DashboardViewModel
{
    public int NombreCommandes { get; set; }
    public int CommandesEnCours { get; set; }
    public decimal ChiffreAffairesPaye { get; set; }
    public decimal PanierMoyen { get; set; }
    public int NombreProduitsActifs { get; set; }
    public IReadOnlyList<Produit> Ruptures { get; set; } = Array.Empty<Produit>();
    public IReadOnlyList<Produit> StockFaible { get; set; } = Array.Empty<Produit>();
    public IReadOnlyList<Commande> Dernieres { get; set; } = Array.Empty<Commande>();
    public Dictionary<string, int> ParStatut { get; set; } = new();
    public List<(string Jour, decimal Montant)> VentesParJour { get; set; } = new();
    public List<(string Categorie, decimal Montant)> VentesParCategorie { get; set; } = new();
}
