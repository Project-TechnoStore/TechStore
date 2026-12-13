using System.ComponentModel.DataAnnotations;

namespace TechStore.Models;

public class Categorie
{
    public int Id { get; set; }

    [Required, StringLength(60)]
    public string Nom { get; set; } = string.Empty;

    /// <summary>Slug lisible pour les URL et nom de l'icône Lucide associée.</summary>
    [StringLength(60)]
    public string Slug { get; set; } = string.Empty;

    [StringLength(40)]
    public string Icone { get; set; } = "package";

    /// <summary>Position dans les menus et sur l'accueil (ordre croissant).</summary>
    public int Ordre { get; set; }

    /// <summary>Photo de la tuile d'accueil choisie par l'administrateur (sinon : photo du produit phare).</summary>
    [StringLength(300)]
    public string? ImageUrl { get; set; }

    public ICollection<Produit> Produits { get; set; } = new List<Produit>();
}

/// <summary>
/// Produit du catalogue. 4.2 : catégorie, référence unique, description, prix, quantité
/// et caractéristiques ; les composants PC portent les champs nécessaires aux contrôles RG08.
/// </summary>
public class Produit
{
    public int Id { get; set; }

    [Required, StringLength(120)]
    public string Nom { get; set; } = string.Empty;

    [Required, StringLength(30)]
    public string Reference { get; set; } = string.Empty;

    [StringLength(60)]
    public string Marque { get; set; } = string.Empty;

    [StringLength(2000)]
    public string Description { get; set; } = string.Empty;

    /// <summary>RG02 — prix positif, en MAD.</summary>
    [Range(0.01, 1_000_000)]
    public decimal Prix { get; set; }

    /// <summary>Prix promotionnel, appliqué entre <see cref="PromoDebut"/> et <see cref="PromoFin"/>.</summary>
    public decimal? PrixPromo { get; set; }
    public DateTime? PromoDebut { get; set; }
    public DateTime? PromoFin { get; set; }

    /// <summary>En dessous de ce stock, le produit est signalé « à réapprovisionner ».</summary>
    [Range(0, 10_000)]
    public int SeuilAlerte { get; set; } = 3;

    /// <summary>RG02 — stock entier ≥ 0.</summary>
    [Range(0, int.MaxValue)]
    public int Stock { get; set; }

    /// <summary>RG07 — un produit déjà commandé est désactivé plutôt que supprimé.</summary>
    public bool Actif { get; set; } = true;

    public bool EnVedette { get; set; }

    /// <summary>Caractéristiques libres « Clé: valeur » séparées par « ; ».</summary>
    [StringLength(1000)]
    public string Caracteristiques { get; set; } = string.Empty;

    public DateTime DateCreation { get; set; } = DateTime.UtcNow;
    /// <summary>Première mise en ligne (produit actif) : sert aux « Nouveautés » des visiteurs.</summary>
    public DateTime? DatePublication { get; set; }
    /// <summary>Dernier niveau d'alerte de stock signalé aux administrateurs : 0 normal, 1 faible, 2 rupture.</summary>
    public int NiveauAlerteStock { get; set; }

    public int CategorieId { get; set; }
    public Categorie? Categorie { get; set; }

    // ----- Champs techniques pour la compatibilité (RG08) -----
    public TypeComposant TypeComposant { get; set; } = TypeComposant.Aucun;

    /// <summary>Socket CPU / carte mère (ex. AM5, LGA1700).</summary>
    [StringLength(20)]
    public string? Socket { get; set; }

    /// <summary>Génération mémoire (DDR4, DDR5) — RAM et carte mère.</summary>
    [StringLength(10)]
    public string? TypeMemoire { get; set; }

    /// <summary>Format de la carte mère (ATX, mATX, ITX).</summary>
    [StringLength(10)]
    public string? FormatCarte { get; set; }

    /// <summary>Formats acceptés par le boîtier, ex. « ATX,mATX,ITX ».</summary>
    [StringLength(40)]
    public string? FormatsSupportes { get; set; }

    /// <summary>Photo du produit, hébergée par le site (chemin relatif sous wwwroot).</summary>
    [StringLength(300)]
    public string? ImageUrl { get; set; }

    /// <summary>Crédit de la photo : auteur et licence (obligatoire pour les licences Creative Commons).</summary>
    [StringLength(400)]
    public string? ImageCredit { get; set; }

    /// <summary>Page d'origine de la photo (Wikimedia Commons) ou null pour une photo envoyée par l'administrateur.</summary>
    [StringLength(400)]
    public string? ImageSource { get; set; }

    /// <summary>Consommation estimée en watts (CPU, GPU…).</summary>
    public int? ConsommationW { get; set; }

    /// <summary>Puissance nominale de l'alimentation en watts.</summary>
    public int? PuissanceW { get; set; }

    /// <summary>Jeton de concurrence optimiste (14.3).</summary>
    [Timestamp]
    public byte[]? RowVersion { get; set; }

    public ICollection<PhotoProduit> Photos { get; set; } = new List<PhotoProduit>();

    public bool EnRupture => Stock <= 0;
    public bool StockFaible => Stock > 0 && Stock <= SeuilAlerte;

    public bool PromoActive(DateTime maintenant) =>
        PrixPromo is { } pp && pp > 0 && pp < Prix
        && (PromoDebut is null || PromoDebut <= maintenant) && (PromoFin is null || PromoFin > maintenant);

    /// <summary>Prix payé aujourd'hui : prix promotionnel s'il est actif, sinon prix catalogue.</summary>
    public decimal PrixActuel => PromoActive(DateTime.UtcNow) ? PrixPromo!.Value : Prix;
    public bool EnPromo => PromoActive(DateTime.UtcNow);
    public int PourcentagePromo => EnPromo ? (int)Math.Round((1 - PrixPromo!.Value / Prix) * 100) : 0;

    /// <summary>Même règle que <see cref="PrixActuel"/>, traduisible en SQL (tri et filtres du catalogue).</summary>
    public static System.Linq.Expressions.Expression<Func<Produit, decimal>> PrixEffectif(DateTime m) =>
        p => p.PrixPromo != null && p.PrixPromo > 0 && p.PrixPromo < p.Prix
             && (p.PromoDebut == null || p.PromoDebut <= m) && (p.PromoFin == null || p.PromoFin > m)
            ? p.PrixPromo.Value : p.Prix;

    /// <summary>Découpe les caractéristiques en paires clé/valeur pour l'affichage et la comparaison.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> ListeCaracteristiques() =>
        Caracteristiques
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(c => c.Split(':', 2, StringSplitOptions.TrimEntries))
            .Where(p => p.Length == 2)
            .Select(p => new KeyValuePair<string, string>(p[0], p[1]))
            .ToList();
}
