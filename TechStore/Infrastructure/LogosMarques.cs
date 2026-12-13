namespace TechStore.Infrastructure;

/// <summary>
/// Logos officiels des marques (pack fourni, PNG transparents dans wwwroot/img/marques).
/// Les dimensions d'affichage sont calculées pour donner à chaque logo le même poids visuel
/// (surface équivalente), sans jamais le déformer : un logo carré (Dell) est plus haut qu'un logo très large (Gigabyte).
/// </summary>
public static class LogosMarques
{
    public sealed record Logo(string Fichier, int Largeur, int Hauteur)
    {
        public string Url => $"/img/marques/{Fichier}.png";
    }

    private static readonly Dictionary<string, Logo> Logos = new(StringComparer.OrdinalIgnoreCase)
    {
        ["AMD"] = new("amd", 79, 19),
        ["Apple"] = new("apple", 24, 30),
        ["ASUS"] = new("asus", 85, 18),
        ["be quiet!"] = new("be-quiet", 83, 18),
        ["Corsair"] = new("corsair", 80, 19),
        ["Dell"] = new("dell", 30, 30),
        ["Gigabyte"] = new("gigabyte", 108, 14),
        ["Intel"] = new("intel", 60, 25),
        ["Kingston"] = new("kingston", 87, 17),
        ["Lenovo"] = new("lenovo-mono", 84, 18),
        ["LG"] = new("lg", 58, 26),
        ["Logitech"] = new("logitech", 70, 21),
        ["MSI"] = new("msi", 68, 22),
        ["NVIDIA"] = new("nvidia", 88, 17),
        ["Samsung"] = new("samsung", 99, 15),
    };

    /// <summary>Logo de la marque, ou null si le pack n'en contient pas (le nom reste alors affiché en texte).</summary>
    public static Logo? Pour(string? marque) => marque is not null && Logos.TryGetValue(marque.Trim(), out var l) ? l : null;
}
