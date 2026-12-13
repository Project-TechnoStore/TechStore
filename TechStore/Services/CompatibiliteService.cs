using TechStore.Models;

namespace TechStore.Services;

/// <summary>
/// Contrôles de compatibilité du configurateur PC (RG08, tableau 10).
/// Les données manquantes sont signalées plutôt que supposées compatibles (15.2).
/// </summary>
public class CompatibiliteService : ICompatibiliteService
{
    /// <summary>Marge de sécurité appliquée à la consommation estimée pour recommander une alimentation.</summary>
    public const double MargeAlimentation = 1.3;
    private const int ConsommationBase = 50; // ventilateurs, USB, carte mère sans donnée…

    public ResultatCompatibilite Verifier(IReadOnlyDictionary<TypeComposant, Produit?> s)
    {
        var r = new ResultatCompatibilite();
        s.TryGetValue(TypeComposant.Processeur, out var cpu);
        s.TryGetValue(TypeComposant.CarteMere, out var cm);
        s.TryGetValue(TypeComposant.Memoire, out var ram);
        s.TryGetValue(TypeComposant.Boitier, out var boitier);
        s.TryGetValue(TypeComposant.Alimentation, out var alim);

        // CPU ↔ carte mère : même socket
        if (cpu is not null && cm is not null)
        {
            if (string.IsNullOrWhiteSpace(cpu.Socket) || string.IsNullOrWhiteSpace(cm.Socket))
                r.Controles.Add(new("Socket CPU / carte mère", NiveauControle.Avertissement, "Donnée de socket manquante : compatibilité à confirmer."));
            else if (!string.Equals(cpu.Socket, cm.Socket, StringComparison.OrdinalIgnoreCase))
                r.Controles.Add(new("Socket CPU / carte mère", NiveauControle.Erreur, $"Le {cpu.Nom} ({cpu.Socket}) ne s'installe pas sur une carte mère {cm.Socket}."));
            else
                r.Controles.Add(new("Socket CPU / carte mère", NiveauControle.Ok, $"Socket {cm.Socket} identique."));

            if (!string.IsNullOrWhiteSpace(cpu.TypeMemoire) && !string.IsNullOrWhiteSpace(cm.TypeMemoire)
                && !string.Equals(cpu.TypeMemoire, cm.TypeMemoire, StringComparison.OrdinalIgnoreCase))
                r.Controles.Add(new("Contrôleur mémoire du CPU", NiveauControle.Erreur, $"Le processeur gère la {cpu.TypeMemoire}, la carte mère utilise la {cm.TypeMemoire}."));
        }

        // RAM ↔ carte mère : génération DDR
        if (ram is not null && cm is not null)
        {
            if (string.IsNullOrWhiteSpace(ram.TypeMemoire) || string.IsNullOrWhiteSpace(cm.TypeMemoire))
                r.Controles.Add(new("Génération DDR", NiveauControle.Avertissement, "Type de mémoire non renseigné : à vérifier."));
            else if (!string.Equals(ram.TypeMemoire, cm.TypeMemoire, StringComparison.OrdinalIgnoreCase))
                r.Controles.Add(new("Génération DDR", NiveauControle.Erreur, $"Barrettes {ram.TypeMemoire} incompatibles avec une carte mère {cm.TypeMemoire}."));
            else
                r.Controles.Add(new("Génération DDR", NiveauControle.Ok, $"{ram.TypeMemoire} prise en charge."));
        }

        // Carte mère ↔ boîtier : format accepté
        if (cm is not null && boitier is not null)
        {
            var formats = (boitier.FormatsSupportes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (string.IsNullOrWhiteSpace(cm.FormatCarte) || formats.Length == 0)
                r.Controles.Add(new("Format carte mère / boîtier", NiveauControle.Avertissement, "Format non renseigné : à vérifier."));
            else if (!formats.Contains(cm.FormatCarte, StringComparer.OrdinalIgnoreCase))
                r.Controles.Add(new("Format carte mère / boîtier", NiveauControle.Erreur, $"Le boîtier accepte {string.Join(", ", formats)}, pas le format {cm.FormatCarte}."));
            else
                r.Controles.Add(new("Format carte mère / boîtier", NiveauControle.Ok, $"Format {cm.FormatCarte} accepté."));
        }

        // Alimentation : puissance nominale ≥ recommandation documentée
        r.ConsommationTotale = ConsommationBase + s.Values.Where(p => p is not null).Sum(p => p!.ConsommationW ?? 0);
        r.PuissanceRecommandee = (int)(Math.Ceiling(r.ConsommationTotale * MargeAlimentation / 50.0) * 50);
        if (alim is not null)
        {
            if (alim.PuissanceW is null)
                r.Controles.Add(new("Puissance d'alimentation", NiveauControle.Avertissement, "Puissance non renseignée."));
            else if (alim.PuissanceW < r.PuissanceRecommandee)
                r.Controles.Add(new("Puissance d'alimentation", NiveauControle.Erreur, $"{alim.PuissanceW} W < {r.PuissanceRecommandee} W recommandés (consommation estimée {r.ConsommationTotale} W × {MargeAlimentation})."));
            else
                r.Controles.Add(new("Puissance d'alimentation", NiveauControle.Ok, $"{alim.PuissanceW} W ≥ {r.PuissanceRecommandee} W recommandés."));
        }

        // Disponibilité de chaque composant
        foreach (var p in s.Values.Where(p => p is not null))
        {
            if (!p!.Actif || p.Stock < 1)
                r.Controles.Add(new("Disponibilité", NiveauControle.Erreur, $"« {p.Nom} » est en rupture de stock."));
        }
        if (s.Values.Any(p => p is not null) && s.Values.Where(p => p is not null).All(p => p!.Actif && p.Stock > 0))
            r.Controles.Add(new("Disponibilité", NiveauControle.Ok, "Tous les composants sélectionnés sont en stock."));

        // Composants essentiels manquants
        var essentiels = new[] { TypeComposant.Processeur, TypeComposant.CarteMere, TypeComposant.Memoire, TypeComposant.Alimentation, TypeComposant.Boitier };
        foreach (var t in essentiels.Where(t => !s.TryGetValue(t, out var p) || p is null))
            r.Controles.Add(new("Composant manquant", NiveauControle.Erreur, $"Sélectionnez : {t.Libelle()}."));

        return r;
    }
}
