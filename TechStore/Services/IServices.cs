using TechStore.Models;
using TechStore.ViewModels;

namespace TechStore.Services;

/// <summary>Contrats des services métier (12.1). Les contrôleurs dépendent des interfaces, pas des implémentations.</summary>
public interface IPanierService
{
    Task<Panier?> ObtenirAsync();
    Task<int> CompterArticlesAsync();
    Task<ResultatOperation> AjouterAsync(int produitId, int quantite = 1);
    Task<ResultatOperation> ModifierQuantiteAsync(int produitId, int quantite);
    Task RetirerAsync(int produitId);
    Task FusionnerPanierInviteAsync(string utilisateurId);
    Task<ResultatOperation> AppliquerCodeAsync(string? code);
    Task RetirerCodeAsync();
}

public interface IStockService
{
    /// <summary>Décrément conditionnel atomique : échoue si le stock est insuffisant (RG04, T09).</summary>
    Task<bool> DecrementerAsync(int produitId, int quantite, string? detail = null);
    Task ReintegrerAsync(Commande commande);

    /// <summary>Ajustement manuel (réception, correction, import) : refusé si le stock deviendrait négatif. Tracé dans l'historique.</summary>
    Task<bool> AjusterAsync(int produitId, int variation, MotifStock motif, string? detail = null);

    /// <summary>Fixe le stock à une valeur exacte et trace la différence.</summary>
    Task FixerAsync(Produit produit, int nouveauStock, MotifStock motif, string? detail = null);
}

public interface ICommandeService
{
    Task<ResultatCommande> ConfirmerAsync(string utilisateurId, CheckoutViewModel saisie);
    Task<ResultatOperation> ChangerStatutAsync(int commandeId, StatutCommande nouveau);
    Task<ResultatOperation> AnnulerAsync(int commandeId, string utilisateurId, bool estAdmin);
    Task<Commande?> ObtenirAsync(int commandeId, string utilisateurId, bool estAdmin);
}

public interface ICompatibiliteService
{
    ResultatCompatibilite Verifier(IReadOnlyDictionary<TypeComposant, Produit?> selection);
}

public record ResultatOperation(bool Succes, string Message)
{
    public static ResultatOperation Ok(string m) => new(true, m);
    public static ResultatOperation Echec(string m) => new(false, m);
}

public record ResultatCommande(bool Succes, string? Erreur, Commande? Commande);

public enum NiveauControle { Ok, Avertissement, Erreur }

public record ControleCompatibilite(string Nom, NiveauControle Niveau, string Message);

public class ResultatCompatibilite
{
    public List<ControleCompatibilite> Controles { get; } = new();
    public int ConsommationTotale { get; set; }
    public int PuissanceRecommandee { get; set; }
    public bool EstValide => Controles.Count > 0 && Controles.All(c => c.Niveau != NiveauControle.Erreur);
}
