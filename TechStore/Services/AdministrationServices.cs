using System.Net;
using System.Net.Mail;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using TechStore.Data;
using TechStore.Models;

namespace TechStore.Services;

// ───────────── Journal d'activité ─────────────

public interface IJournalService
{
    /// <summary>Enregistre une action de l'utilisateur connecté (ou « système »). Ajout seul, jamais modifié.</summary>
    Task AjouterAsync(string action, string? cible = null, string? detail = null);
}

public class JournalService : IJournalService
{
    private readonly TechStoreDbContext _db;
    private readonly IHttpContextAccessor _http;
    public JournalService(TechStoreDbContext db, IHttpContextAccessor http) { _db = db; _http = http; }

    public static string AuteurCourant(IHttpContextAccessor http) =>
        http.HttpContext?.User.Identity?.IsAuthenticated == true ? http.HttpContext.User.Identity!.Name ?? "inconnu" : "système";

    public async Task AjouterAsync(string action, string? cible = null, string? detail = null)
    {
        _db.Journal.Add(new JournalActivite
        {
            Action = Tronquer(action, 60)!,
            Cible = Tronquer(cible, 160),
            Detail = Tronquer(detail, 500),
            Auteur = AuteurCourant(_http),
            UtilisateurId = _http.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier),
            Date = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();
    }

    private static string? Tronquer(string? s, int max) => s is null ? null : s.Length <= max ? s : s[..max];
}

// ───────────── E-mail (code de double authentification) ─────────────

public class SmtpOptions
{
    public const string Section = "Smtp";
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public string? Utilisateur { get; set; }
    public string? MotDePasse { get; set; }
    public string Expediteur { get; set; } = "no-reply@techstore.ma";
    public bool Ssl { get; set; } = true;
}

public interface IEnvoiEmail
{
    /// <summary>Vrai si un serveur SMTP est configuré, ou en développement (le message est alors écrit dans le journal).</summary>
    bool Disponible { get; }
    bool ModeDeveloppement { get; }
    Task<bool> EnvoyerAsync(string destinataire, string sujet, string texte);
}

public class EnvoiEmail : IEnvoiEmail
{
    private readonly SmtpOptions _opt;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<EnvoiEmail> _log;

    public EnvoiEmail(IOptions<SmtpOptions> opt, IWebHostEnvironment env, ILogger<EnvoiEmail> log)
    {
        _opt = opt.Value;
        _env = env;
        _log = log;
    }

    private bool SmtpConfigure => !string.IsNullOrWhiteSpace(_opt.Host);
    public bool ModeDeveloppement => !SmtpConfigure && _env.IsDevelopment();
    public bool Disponible => SmtpConfigure || _env.IsDevelopment();

    public async Task<bool> EnvoyerAsync(string destinataire, string sujet, string texte)
    {
        if (!SmtpConfigure)
        {
            if (!_env.IsDevelopment()) return false;
            // Développement sans SMTP : le message n'est pas envoyé, il est écrit dans la console du serveur.
            _log.LogWarning("[E-mail de développement, non envoyé] À {Destinataire} — {Sujet} — {Texte}", Masquer(destinataire), sujet, texte);
            return true;
        }
        try
        {
            using var client = new SmtpClient(_opt.Host, _opt.Port) { EnableSsl = _opt.Ssl };
            if (!string.IsNullOrEmpty(_opt.Utilisateur))
                client.Credentials = new NetworkCredential(_opt.Utilisateur, _opt.MotDePasse);
            using var m = new MailMessage(_opt.Expediteur, destinataire, sujet, texte);
            await client.SendMailAsync(m);
            return true;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Envoi d'e-mail impossible.");
            return false;
        }
    }

    private static string Masquer(string email)
    {
        var at = email.IndexOf('@');
        return at <= 1 ? "***" : email[0] + new string('*', at - 1) + email[at..];
    }
}

// ───────────── Contenu modifiable de l'accueil ─────────────

public interface IContenuSite
{
    Task<IReadOnlyDictionary<string, string>> LireAsync();
    Task EnregistrerAsync(IDictionary<string, string> valeurs);
}

public class ContenuSite : IContenuSite
{
    private const string CleCache = "contenu-site";
    private readonly TechStoreDbContext _db;
    private readonly IMemoryCache _cache;

    /// <summary>Champs modifiables, libellés, longueurs maximales et valeurs par défaut (texte d'origine du site).</summary>
    public static readonly (string Cle, string Libelle, int Max, string Defaut)[] Champs =
    {
        ("hero.pill", "Bandeau au-dessus du titre", 120, "Configurateur PC avec vérification de compatibilité"),
        ("hero.titre1", "Titre (première ligne)", 60, "Le matériel qui suit"),
        ("hero.titre2", "Titre (deuxième ligne, en dégradé)", 60, "vos ambitions."),
        ("hero.texte", "Texte d'introduction", 300, "Portables, composants et périphériques avec des fiches précises, un stock à jour et un configurateur qui vérifie la compatibilité de votre PC avant l'achat."),
        ("badge1.titre", "Badge du haut : titre", 40, "Compatibilité vérifiée"),
        ("badge1.texte", "Badge du haut : texte", 60, "Socket · DDR · format · watts"),
        ("badge2.titre", "Badge du bas : titre", 40, "Paiement à la livraison"),
        ("badge2.texte", "Badge du bas : texte", 60, "Partout au Maroc"),
    };

    public ContenuSite(TechStoreDbContext db, IMemoryCache cache) { _db = db; _cache = cache; }

    public async Task<IReadOnlyDictionary<string, string>> LireAsync()
    {
        if (_cache.TryGetValue(CleCache, out IReadOnlyDictionary<string, string>? c) && c is not null) return c;
        var enBase = await _db.ParametresSite.AsNoTracking().ToDictionaryAsync(p => p.Cle, p => p.Valeur);
        var d = Champs.ToDictionary(x => x.Cle, x => enBase.TryGetValue(x.Cle, out var v) && !string.IsNullOrWhiteSpace(v) ? v : x.Defaut);
        _cache.Set(CleCache, (IReadOnlyDictionary<string, string>)d, TimeSpan.FromHours(1));
        return d;
    }

    public async Task EnregistrerAsync(IDictionary<string, string> valeurs)
    {
        var existants = await _db.ParametresSite.ToDictionaryAsync(p => p.Cle);
        foreach (var (cle, _, max, _) in Champs)
        {
            if (!valeurs.TryGetValue(cle, out var v)) continue;
            v = (v ?? "").Trim();
            if (v.Length > max) v = v[..max];
            if (existants.TryGetValue(cle, out var p)) p.Valeur = v;
            else _db.ParametresSite.Add(new ParametreSite { Cle = cle, Valeur = v });
        }
        await _db.SaveChangesAsync();
        _cache.Remove(CleCache);
    }
}

// ───────────── Codes promo ─────────────

public record EvaluationPromo(CodePromo? Code, decimal Remise, string? Refus);

public interface IPromoService
{
    /// <summary>Vérifie un code pour un sous-total donné et calcule la remise.</summary>
    Task<EvaluationPromo> EvaluerAsync(string? code, decimal sousTotal);
    static string Normaliser(string? code) => (code ?? "").Trim().ToUpperInvariant();
}

public class PromoService : IPromoService
{
    private readonly TechStoreDbContext _db;
    public PromoService(TechStoreDbContext db) => _db = db;

    public async Task<EvaluationPromo> EvaluerAsync(string? code, decimal sousTotal)
    {
        var c = IPromoService.Normaliser(code);
        if (c.Length == 0) return new(null, 0, null);
        var promo = await _db.CodesPromo.AsNoTracking().FirstOrDefaultAsync(x => x.Code == c);
        if (promo is null) return new(null, 0, $"Le code {c} n'existe pas.");
        var refus = promo.Refus(sousTotal, DateTime.UtcNow);
        return refus is null ? new(promo, promo.CalculerRemise(sousTotal), null) : new(promo, 0, refus);
    }
}
