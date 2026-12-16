using System.Security.Cryptography;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using TechStore.Data;
using TechStore.Infrastructure;
using TechStore.Models;
using TechStore.Services;

var builder = WebApplication.CreateBuilder(args);

// Ne pas annoncer le serveur web dans les réponses.
builder.WebHost.ConfigureKestrel(o => o.AddServerHeader = false);

// ── Persistance : EF Core + SQL Server ──
// Notifications : les intercepteurs repèrent les changements utiles à l'enregistrement et les publient après validation.
builder.Services.AddSingleton<IFileNotifications, FileNotifications>();
builder.Services.AddScoped<TamponEvenements>();
builder.Services.AddScoped<CapteurSaveChanges>();
builder.Services.AddScoped<CapteurTransactions>();
builder.Services.AddDbContext<TechStoreDbContext>((sp, options) =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("TechStore"))
           .AddInterceptors(sp.GetRequiredService<CapteurSaveChanges>(), sp.GetRequiredService<CapteurTransactions>()));

// ── Comptes : ASP.NET Core Identity + rôles ──
builder.Services.AddIdentity<Utilisateur, IdentityRole>(o =>
    {
        o.User.RequireUniqueEmail = true;
        o.Password.RequiredLength = 8;
        o.Password.RequireNonAlphanumeric = false;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        o.Lockout.AllowedForNewUsers = true;
        o.SignIn.RequireConfirmedAccount = false;
    })
    .AddEntityFrameworkStores<TechStoreDbContext>()
    .AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/Compte/Connexion";
    o.LogoutPath = "/Compte/Deconnexion";
    o.AccessDeniedPath = "/Compte/AccesRefuse";
    o.Cookie.Name = "ts_session";
    o.Cookie.HttpOnly = true;
    o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.ExpireTimeSpan = TimeSpan.FromHours(8);
    o.SlidingExpiration = true;
});

// Jeton anti-CSRF : cookie inaccessible au JavaScript et limité au site.
builder.Services.AddAntiforgery(o =>
{
    o.Cookie.Name = "ts_csrf";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;
    // Toujours « Secure » en production ; le développement local tourne aussi en HTTP simple.
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    o.HeaderName = "RequestVerificationToken";
});

// Limite de tentatives sur la connexion et l'inscription (par adresse IP) : 10 envois par minute.
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("auth", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "inconnu",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

// En-têtes de sécurité HTTP en production (HSTS 1 an).
builder.Services.AddHsts(o => { o.MaxAge = TimeSpan.FromDays(365); o.IncludeSubDomains = true; });

// ── Services métier (injection de dépendances) ──
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IPanierService, PanierService>();
builder.Services.AddScoped<IStockService, StockService>();
builder.Services.AddScoped<ICommandeService, CommandeService>();
builder.Services.AddSingleton<ICompatibiliteService, CompatibiliteService>();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<IJournalService, JournalService>();
builder.Services.AddScoped<IPromoService, PromoService>();
builder.Services.AddScoped<IContenuSite, ContenuSite>();
// E-mail (code de double authentification) : serveur SMTP lu dans les user-secrets ; en développement sans SMTP, le code est écrit dans la console.
builder.Services.Configure<SmtpOptions>(builder.Configuration.GetSection(SmtpOptions.Section));
builder.Services.AddSingleton<IEnvoiEmail, EnvoiEmail>();
// Un compte suspendu ou un mot de passe changé déconnecte les sessions ouvertes en moins d'une minute.
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));

// Photos : API Wikimedia Commons (HTTPS uniquement), import en arrière-plan au démarrage.
builder.Services.AddHttpClient(PhotoProduitService.ClientHttp, c =>
{
    c.BaseAddress = new Uri("https://commons.wikimedia.org/");
    c.Timeout = TimeSpan.FromSeconds(20);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("TechStoreCatalog/1.0 (catalogue photos)");
});
builder.Services.AddScoped<IPhotoProduitService, PhotoProduitService>();
builder.Services.AddHostedService<SynchronisationPhotosService>();

// Paiement par carte : Stripe Checkout en mode TEST. Clés lues dans les user-secrets / variables d'environnement.
builder.Services.Configure<StripeOptions>(builder.Configuration.GetSection(StripeOptions.Section));
// Banque de démonstration : uniquement en développement, jamais en production.
builder.Services.PostConfigure<StripeOptions>(o => o.BanqueDemo &= builder.Environment.IsDevelopment());
builder.Services.AddScoped<IPaiementStripeService, PaiementStripeService>();
builder.Services.AddHostedService<ReconciliationPaiementsService>();

// Notifications temps réel (SignalR) : visiteurs, clients, administrateurs.
builder.Services.AddSignalR();
builder.Services.AddScoped<ServiceNotifications>();
builder.Services.AddHostedService<NotificationsWorker>();

// ── Performance : compression Brotli/Gzip des fichiers texte statiques (CSS, JS, SVG, JSON) ──
// Les pages HTML ne sont pas compressées : elles contiennent le jeton anti-CSRF (protection contre l'attaque BREACH).
builder.Services.AddResponseCompression(o =>
{
    o.EnableForHttps = true;
    o.Providers.Add<Microsoft.AspNetCore.ResponseCompression.BrotliCompressionProvider>();
    o.Providers.Add<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProvider>();
    o.MimeTypes = ["text/css", "text/javascript", "application/javascript", "image/svg+xml",
                   "application/json", "application/manifest+json", "image/x-icon"];
});
builder.Services.Configure<Microsoft.AspNetCore.ResponseCompression.BrotliCompressionProviderOptions>(
    o => o.Level = System.IO.Compression.CompressionLevel.Optimal);
builder.Services.Configure<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProviderOptions>(
    o => o.Level = System.IO.Compression.CompressionLevel.Optimal);

// ── MVC + anti-CSRF automatique sur tous les POST ──
builder.Services.AddControllersWithViews(o =>
    o.Filters.Add(new Microsoft.AspNetCore.Mvc.AutoValidateAntiforgeryTokenAttribute()));

var app = builder.Build();

// Garde-fou : une clé Stripe « live » est ignorée (le site ne traite que des paiements de test).
var cleStripe = app.Configuration["Stripe:SecretKey"];
if (!string.IsNullOrEmpty(cleStripe) && !cleStripe.StartsWith("sk_test_") && !cleStripe.StartsWith("rk_test_"))
    app.Logger.LogWarning("Stripe:SecretKey n'est pas une clé de test : paiement par carte désactivé.");
else if (string.IsNullOrEmpty(cleStripe))
    app.Logger.LogInformation(app.Environment.IsDevelopment()
        ? "Stripe non configuré : paiement par carte via la banque de démonstration intégrée (cartes de test)."
        : "Stripe non configuré : seul le paiement à la livraison est proposé (voir README).");

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");   // aucune pile d'exécution exposée
    app.UseHsts();
}

// En-têtes de sécurité + Content-Security-Policy avec nonce (seuls les scripts du site s'exécutent).
app.Use(async (ctx, next) =>
{
    var nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
    ctx.Items[EnTetesSecurite.CleNonce] = nonce;
    ctx.Response.OnStarting(() =>
    {
        var h = ctx.Response.Headers;
        h["Content-Security-Policy"] =
            "default-src 'self'; " +
            $"script-src 'self' 'nonce-{nonce}'; " +
            "style-src 'self' 'unsafe-inline'; " +
            "img-src 'self' data: blob:; " +
            "font-src 'self'; connect-src 'self'; " +
            "object-src 'none'; base-uri 'self'; form-action 'self' https://checkout.stripe.com; frame-ancestors 'none'";
        h["X-Content-Type-Options"] = "nosniff";
        h["X-Frame-Options"] = "DENY";
        h["Referrer-Policy"] = "strict-origin-when-cross-origin";
        h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=()";
        h["Cross-Origin-Opener-Policy"] = "same-origin";
        if (ctx.Request.Path.StartsWithSegments("/Compte") || ctx.Request.Path.StartsWithSegments("/Commande")
            || ctx.Request.Path.StartsWithSegments("/Admin") || ctx.Request.Path.StartsWithSegments("/mes-commandes"))
            h["Cache-Control"] = "no-store";   // pages personnelles : jamais en cache
        return Task.CompletedTask;
    });
    await next();
});

app.UseStatusCodePagesWithReExecute("/Home/Statut/{0}");

app.UseHttpsRedirection();
app.UseResponseCompression();
// Cache navigateur : un an pour les fichiers versionnés (?v=… ajouté par asp-append-version)
// et les photos produits (nom unique), sept jours pour le reste (polices, logos, bibliothèques).
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        var req = ctx.Context.Request;
        var immuable = req.Query.ContainsKey("v") || req.Path.StartsWithSegments("/img/produits");
        ctx.Context.Response.Headers.CacheControl = immuable
            ? "public, max-age=31536000, immutable"
            : "public, max-age=604800";
    }
});
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapHub<NotificationsHub>("/hubs/notifications");
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

await SeedData.InitialiserAsync(app.Services);

app.Run();
