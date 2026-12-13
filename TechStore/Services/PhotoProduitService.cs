using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using TechStore.Data;
using TechStore.Models;

namespace TechStore.Services;

/// <summary>Photos des produits : import depuis l'API Wikimedia Commons ou envoi par l'administrateur.</summary>
public interface IPhotoProduitService
{
    /// <summary>Importe une photo Commons : <paramref name="fichierOuRecherche"/> est un titre « File:… » ou des mots-clés.</summary>
    Task<ResultatOperation> ImporterCommonsAsync(Produit produit, string? fichierOuRecherche, CancellationToken ct = default);

    /// <summary>Enregistre une photo envoyée depuis l'administration (JPEG, PNG ou WebP, 3 Mo maximum).</summary>
    Task<ResultatOperation> EnregistrerEnvoiAsync(Produit produit, IFormFile fichier, CancellationToken ct = default);

    /// <summary>Enregistre une image contrôlée (galerie produit ou tuile de catégorie) et renvoie son URL.</summary>
    Task<(ResultatOperation Resultat, string? Url)> EnregistrerFichierAsync(IFormFile fichier, string dossier, string prefixe, CancellationToken ct = default);

    /// <summary>Supprime une image hébergée par le site (ignoré pour toute autre adresse).</summary>
    void SupprimerFichier(string? url);
}

public sealed class PhotoProduitService : IPhotoProduitService
{
    public const string ClientHttp = "commons";
    private const long TailleMax = 3 * 1024 * 1024;
    private const int LargeurVignette = 960;
    private static readonly Regex Balises = new("<[^>]+>", RegexOptions.Compiled);

    private readonly IHttpClientFactory _http;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<PhotoProduitService> _log;

    public PhotoProduitService(IHttpClientFactory http, IWebHostEnvironment env, ILogger<PhotoProduitService> log)
    {
        _http = http; _env = env; _log = log;
    }

    private string Dossier
    {
        get
        {
            var d = Path.Combine(_env.WebRootPath, "img", "produits");
            Directory.CreateDirectory(d);
            return d;
        }
    }

    public async Task<ResultatOperation> ImporterCommonsAsync(Produit produit, string? fichierOuRecherche, CancellationToken ct = default)
    {
        var client = _http.CreateClient(ClientHttp);
        var titre = fichierOuRecherche?.Trim();
        if (string.IsNullOrEmpty(titre)) titre = $"{produit.Marque} {produit.Nom}";

        try
        {
            if (!titre.StartsWith("File:", StringComparison.OrdinalIgnoreCase))
            {
                titre = await RechercherAsync(client, titre, ct);
                if (titre is null) return ResultatOperation.Echec("Aucune photo trouvée sur Wikimedia Commons pour cette recherche.");
            }

            // imageinfo : URL d'une vignette redimensionnée + métadonnées (auteur, licence).
            var url = "w/api.php?action=query&format=json&formatversion=2&prop=imageinfo"
                    + "&iiprop=url|mime|extmetadata&iiurlwidth=" + LargeurVignette
                    + "&titles=" + Uri.EscapeDataString(titre);
            using var doc = JsonDocument.Parse(await LireTexteAsync(client, url, ct));
            var page = doc.RootElement.GetProperty("query").GetProperty("pages")[0];
            if (!page.TryGetProperty("imageinfo", out var infos)) return ResultatOperation.Echec("Fichier introuvable sur Wikimedia Commons.");
            var info = infos[0];

            var vignette = info.TryGetProperty("thumburl", out var t) ? t.GetString() : info.GetProperty("url").GetString();
            var source = info.GetProperty("descriptionurl").GetString();
            if (vignette is null || !Uri.TryCreate(vignette, UriKind.Absolute, out var uriImage) || uriImage.Scheme != Uri.UriSchemeHttps || !uriImage.Host.EndsWith(".wikimedia.org", StringComparison.OrdinalIgnoreCase))
                return ResultatOperation.Echec("Adresse d'image inattendue : import annulé.");

            var meta = info.GetProperty("extmetadata");
            string Champ(string nom) => meta.TryGetProperty(nom, out var v) && v.TryGetProperty("value", out var val)
                ? WebUtility.HtmlDecode(Balises.Replace(val.GetString() ?? "", "")).Trim() : "";
            var auteur = Champ("Artist");
            var licence = Champ("LicenseShortName");
            if (licence.Length == 0) return ResultatOperation.Echec("Licence de la photo inconnue : import refusé.");

            // Téléchargement de l'image, hébergée ensuite par le site (aucune requête des visiteurs vers un tiers).
            using var reponse = await GetAvecReessaiAsync(client, uriImage, ct);
            reponse.EnsureSuccessStatusCode();
            if (reponse.Content.Headers.ContentLength > TailleMax) return ResultatOperation.Echec("Image trop volumineuse.");
            var octets = await reponse.Content.ReadAsByteArrayAsync(ct);
            var extension = ExtensionImage(octets);
            if (extension is null || octets.Length > TailleMax) return ResultatOperation.Echec("Le fichier reçu n'est pas une image valide.");

            await RemplacerFichierAsync(produit, octets, extension, ct);
            produit.ImageCredit = Tronquer($"{(auteur.Length > 0 ? auteur : "Auteur inconnu")} · {licence} · Wikimedia Commons", 400);
            produit.ImageSource = Tronquer(source, 400);
            return ResultatOperation.Ok("Photo importée depuis Wikimedia Commons.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            _log.LogWarning("Import Commons impossible pour {Reference} : {Erreur}", produit.Reference, ex.Message);
            return ResultatOperation.Echec("Wikimedia Commons est injoignable pour le moment. Réessayez plus tard.");
        }
    }

    public async Task<ResultatOperation> EnregistrerEnvoiAsync(Produit produit, IFormFile fichier, CancellationToken ct = default)
    {
        if (fichier.Length == 0 || fichier.Length > TailleMax) return ResultatOperation.Echec("La photo doit faire moins de 3 Mo.");
        using var ms = new MemoryStream();
        await fichier.CopyToAsync(ms, ct);
        var octets = ms.ToArray();
        // Le type est déduit du contenu (signature du fichier), jamais du nom ni du Content-Type envoyé.
        var extension = ExtensionImage(octets);
        if (extension is null) return ResultatOperation.Echec("Format refusé : envoyez une image JPEG, PNG ou WebP.");

        await RemplacerFichierAsync(produit, octets, extension, ct);
        produit.ImageCredit = "Photo TechStore";
        produit.ImageSource = null;
        return ResultatOperation.Ok("Photo enregistrée.");
    }

    public async Task<(ResultatOperation Resultat, string? Url)> EnregistrerFichierAsync(IFormFile fichier, string dossier, string prefixe, CancellationToken ct = default)
    {
        if (dossier is not ("produits" or "categories")) throw new ArgumentException("Dossier non autorisé.", nameof(dossier));
        if (fichier.Length == 0 || fichier.Length > TailleMax) return (ResultatOperation.Echec($"« {Nom(fichier)} » : la photo doit faire moins de 3 Mo."), null);
        using var ms = new MemoryStream();
        await fichier.CopyToAsync(ms, ct);
        var octets = ms.ToArray();
        var extension = ExtensionImage(octets);
        if (extension is null) return (ResultatOperation.Echec($"« {Nom(fichier)} » : format refusé (JPEG, PNG ou WebP)."), null);

        var d = Path.Combine(_env.WebRootPath, "img", dossier);
        Directory.CreateDirectory(d);
        var base_ = Regex.Replace(prefixe.ToLowerInvariant(), "[^a-z0-9-]", "-");
        var nom = $"{(base_.Length > 26 ? base_[..26] : base_)}-{Guid.NewGuid():N}{extension}";
        await File.WriteAllBytesAsync(Path.Combine(d, nom), octets, ct);
        return (ResultatOperation.Ok("Photo enregistrée."), $"/img/{dossier}/{nom}");
    }

    public void SupprimerFichier(string? url)
    {
        if (string.IsNullOrEmpty(url)) return;
        foreach (var dossier in new[] { "produits", "categories" })
        {
            if (!url.StartsWith($"/img/{dossier}/")) continue;
            var racine = Path.GetFullPath(Path.Combine(_env.WebRootPath, "img", dossier));
            var chemin = Path.GetFullPath(Path.Combine(racine, Path.GetFileName(url)));
            if (chemin.StartsWith(racine) && File.Exists(chemin)) File.Delete(chemin);
        }
    }

    private static string Nom(IFormFile f) => Path.GetFileName(f.FileName) is { Length: > 0 and <= 60 } n ? n : "fichier";

    /// <summary>GET avec respect de la limite de débit de Wikimedia (429 → attente Retry-After, 5 essais).</summary>
    private static async Task<HttpResponseMessage> GetAvecReessaiAsync(HttpClient client, Uri url, CancellationToken ct)
    {
        for (var essai = 1; ; essai++)
        {
            var reponse = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            if ((int)reponse.StatusCode != 429 || essai == 5) return reponse;
            var attente = reponse.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(15 * essai);
            reponse.Dispose();
            await Task.Delay(attente > TimeSpan.FromMinutes(2) ? TimeSpan.FromMinutes(2) : attente, ct);
        }
    }

    private static async Task<string> LireTexteAsync(HttpClient client, string url, CancellationToken ct)
    {
        using var r = await GetAvecReessaiAsync(client, new Uri(url, UriKind.Relative), ct);
        r.EnsureSuccessStatusCode();
        return await r.Content.ReadAsStringAsync(ct);
    }

    private async Task<string?> RechercherAsync(HttpClient client, string recherche, CancellationToken ct)
    {
        var url = "w/api.php?action=query&format=json&formatversion=2&list=search&srnamespace=6&srlimit=5"
                + "&srsearch=" + Uri.EscapeDataString(recherche + " filetype:bitmap");
        using var doc = JsonDocument.Parse(await LireTexteAsync(client, url, ct));
        foreach (var r in doc.RootElement.GetProperty("query").GetProperty("search").EnumerateArray())
            return r.GetProperty("title").GetString();
        return null;
    }

    private async Task RemplacerFichierAsync(Produit produit, byte[] octets, string extension, CancellationToken ct)
    {
        // Nom généré par le serveur : aucune donnée fournie par l'utilisateur dans le chemin.
        var nom = $"{Regex.Replace(produit.Reference.ToLowerInvariant(), "[^a-z0-9-]", "-")}-{Guid.NewGuid():N}"[..Math.Min(60, produit.Reference.Length + 33)] + extension;
        await File.WriteAllBytesAsync(Path.Combine(Dossier, nom), octets, ct);
        SupprimerAncienne(produit.ImageUrl);
        produit.ImageUrl = "/img/produits/" + nom;
    }

    private void SupprimerAncienne(string? url)
    {
        if (string.IsNullOrEmpty(url) || !url.StartsWith("/img/produits/")) return;
        var chemin = Path.GetFullPath(Path.Combine(Dossier, Path.GetFileName(url)));
        if (chemin.StartsWith(Path.GetFullPath(Dossier)) && File.Exists(chemin)) File.Delete(chemin);
    }

    /// <summary>Reconnaît JPEG, PNG et WebP par leur signature binaire.</summary>
    private static string? ExtensionImage(byte[] o)
    {
        if (o.Length > 3 && o[0] == 0xFF && o[1] == 0xD8 && o[2] == 0xFF) return ".jpg";
        if (o.Length > 8 && o[0] == 0x89 && o[1] == 0x50 && o[2] == 0x4E && o[3] == 0x47) return ".png";
        if (o.Length > 12 && o[0] == 'R' && o[1] == 'I' && o[2] == 'F' && o[3] == 'F' && o[8] == 'W' && o[9] == 'E' && o[10] == 'B' && o[11] == 'P') return ".webp";
        return null;
    }

    private static string? Tronquer(string? s, int max) => s is null ? null : s.Length <= max ? s : s[..max];
}

/// <summary>
/// Au démarrage, complète en arrière-plan les photos manquantes (sans bloquer le site ;
/// si Internet est indisponible, les produits gardent leur icône et l'import sera retenté au prochain démarrage).
/// </summary>
public sealed class SynchronisationPhotosService : BackgroundService
{
    private readonly IServiceProvider _services;
    private readonly ILogger<SynchronisationPhotosService> _log;

    public SynchronisationPhotosService(IServiceProvider services, ILogger<SynchronisationPhotosService> log)
    {
        _services = services; _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
        using var scope = _services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TechStoreDbContext>();
        var photos = scope.ServiceProvider.GetRequiredService<IPhotoProduitService>();

        var sansPhoto = await db.Produits.Where(p => p.ImageUrl == null).OrderBy(p => p.Id).ToListAsync(stoppingToken);
        if (sansPhoto.Count == 0) return;
        _log.LogInformation("Import des photos : {Nombre} produit(s) sans photo.", sansPhoto.Count);

        var importees = 0;
        foreach (var p in sansPhoto)
        {
            var fichier = PhotosCatalogue.Fichiers.GetValueOrDefault(p.Reference);
            var r = await photos.ImporterCommonsAsync(p, fichier, stoppingToken);
            if (r.Succes) { importees++; await db.SaveChangesAsync(stoppingToken); }
            else
            {
                _log.LogWarning("Photo non importée pour {Reference} : {Message}", p.Reference, r.Message);
                if (r.Message.Contains("injoignable")) break;   // hors ligne ou limite atteinte : nouvel essai au prochain démarrage
            }
            await Task.Delay(TimeSpan.FromSeconds(4), stoppingToken); // respect du débit de l'API
        }
        _log.LogInformation("Import des photos terminé : {Importees}/{Total}.", importees, sansPhoto.Count);
    }
}
