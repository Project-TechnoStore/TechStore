using System.Data.Common;
using System.Security.Claims;
using System.Threading.Channels;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using TechStore.Data;
using TechStore.Models;

namespace TechStore.Services;

// ═══════════════════════════════════════════════════════════════════════
//  Notifications : trois acteurs
//  · Visiteur : nouveautés seulement (aucune donnée personnelle ; lettre facultative avec double confirmation).
//  · Client : avancement de SES commandes (toujours), promotions et produits suivis (selon ses préférences).
//  · Administrateur : ventes, stock, nouveaux clients, sécurité — seulement les événements qu'il n'a pas déclenchés lui-même.
// ═══════════════════════════════════════════════════════════════════════

/// <summary>Hub temps réel. Les visiteurs anonymes reçoivent les nouveautés ; un utilisateur connecté reçoit en plus ses notifications.</summary>
public class NotificationsHub : Hub { }

public enum Acteur { Systeme, Client, Admin }

public abstract record EvenementNotif;
public record EvtNouvelleCommande(int CommandeId) : EvenementNotif;
public record EvtStatutCommande(int CommandeId, StatutCommande Ancien, StatutCommande Nouveau, Acteur Par) : EvenementNotif;
public record EvtPaiement(int CommandeId, StatutPaiement Nouveau, Acteur Par) : EvenementNotif;
public record EvtSuivi(int CommandeId) : EvenementNotif;
public record EvtCodePromo(int CodePromoId) : EvenementNotif;
public enum ActionCompte { Inscription, AdminCree, Suspendu, Reactive }
public record EvtCompte(string UtilisateurId, ActionCompte Action, string? Auteur) : EvenementNotif;
public record EvtMessageContact(int MessageId) : EvenementNotif;
public record EvtReponseContact(int MessageId) : EvenementNotif;

/// <summary>File d'attente en mémoire entre l'enregistrement en base et l'envoi des notifications.</summary>
public interface IFileNotifications
{
    void Publier(EvenementNotif e);
    IAsyncEnumerable<EvenementNotif> LireAsync(CancellationToken ct);
}

public class FileNotifications : IFileNotifications
{
    private readonly Channel<EvenementNotif> _canal = Channel.CreateBounded<EvenementNotif>(new BoundedChannelOptions(5000) { FullMode = BoundedChannelFullMode.DropOldest });
    public void Publier(EvenementNotif e) => _canal.Writer.TryWrite(e);
    public IAsyncEnumerable<EvenementNotif> LireAsync(CancellationToken ct) => _canal.Reader.ReadAllAsync(ct);
}

/// <summary>
/// Repère les changements qui intéressent quelqu'un (nouvelle commande, statut, paiement, suivi, code promo) au moment de
/// l'enregistrement, quel que soit le code qui les a faits (back-office, client, webhook Stripe, tâche de fond).
/// Les événements ne partent qu'une fois la transaction validée : une commande annulée par un rollback ne notifie personne.
/// </summary>
public class TamponEvenements
{
    private readonly IFileNotifications _file;
    private readonly IHttpContextAccessor _http;
    private readonly List<Func<EvenementNotif?>> _enCours = new();
    private readonly List<EvenementNotif> _valides = new();

    public TamponEvenements(IFileNotifications file, IHttpContextAccessor http) { _file = file; _http = http; }

    private Acteur ActeurCourant(string? proprietaireCommande = null)
    {
        var u = _http.HttpContext?.User;
        if (u?.Identity?.IsAuthenticated != true) return Acteur.Systeme;
        if (u.IsInRole(Roles.Administrateur)) return Acteur.Admin;
        return proprietaireCommande is null || u.FindFirstValue(ClaimTypes.NameIdentifier) == proprietaireCommande ? Acteur.Client : Acteur.Systeme;
    }

    public void Capturer(DbContext ctx)
    {
        _enCours.Clear();
        ctx.ChangeTracker.DetectChanges();
        foreach (var e in ctx.ChangeTracker.Entries())
        {
            switch (e.Entity)
            {
                case Commande c when e.State == EntityState.Added:
                    _enCours.Add(() => new EvtNouvelleCommande(c.Id));
                    break;
                case Commande c when e.State == EntityState.Modified:
                    var st = e.Property(nameof(Commande.Statut));
                    if (st.IsModified && !Equals(st.OriginalValue, st.CurrentValue))
                    {
                        var ancien = (StatutCommande)st.OriginalValue!;
                        var par = ActeurCourant(c.UtilisateurId);
                        _enCours.Add(() => new EvtStatutCommande(c.Id, ancien, c.Statut, par));
                    }
                    var suivi = e.Property(nameof(Commande.NumeroSuivi));
                    if (suivi.IsModified && c.NumeroSuivi is not null && !Equals(suivi.OriginalValue, suivi.CurrentValue))
                        _enCours.Add(() => new EvtSuivi(c.Id));
                    break;
                case Paiement p when e.State == EntityState.Modified:
                    var sp = e.Property(nameof(Paiement.Statut));
                    if (sp.IsModified && !Equals(sp.OriginalValue, sp.CurrentValue))
                    {
                        var parP = ActeurCourant();
                        _enCours.Add(() => new EvtPaiement(p.CommandeId, p.Statut, parP));
                    }
                    break;
                case CodePromo cp when e.State == EntityState.Added && cp.Actif:
                    _enCours.Add(() => new EvtCodePromo(cp.Id));
                    break;
            }
        }
    }

    public void Enregistre(DbContext ctx)
    {
        foreach (var f in _enCours) if (f() is { } ev) _valides.Add(ev);
        _enCours.Clear();
        if (ctx.Database.CurrentTransaction is null) Vider();
    }

    public void Echec() => _enCours.Clear();
    public void Annule() { _enCours.Clear(); _valides.Clear(); }

    public void Vider()
    {
        foreach (var ev in _valides) _file.Publier(ev);
        _valides.Clear();
    }
}

public class CapteurSaveChanges : SaveChangesInterceptor
{
    private readonly TamponEvenements _t;
    public CapteurSaveChanges(TamponEvenements t) => _t = t;

    public override InterceptionResult<int> SavingChanges(DbContextEventData d, InterceptionResult<int> r)
    { if (d.Context is not null) _t.Capturer(d.Context); return r; }
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData d, InterceptionResult<int> r, CancellationToken ct = default)
    { if (d.Context is not null) _t.Capturer(d.Context); return ValueTask.FromResult(r); }
    public override int SavedChanges(SaveChangesCompletedEventData d, int r)
    { if (d.Context is not null) _t.Enregistre(d.Context); return r; }
    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData d, int r, CancellationToken ct = default)
    { if (d.Context is not null) _t.Enregistre(d.Context); return ValueTask.FromResult(r); }
    public override void SaveChangesFailed(DbContextErrorEventData d) => _t.Echec();
    public override Task SaveChangesFailedAsync(DbContextErrorEventData d, CancellationToken ct = default) { _t.Echec(); return Task.CompletedTask; }
}

public class CapteurTransactions : DbTransactionInterceptor
{
    private readonly TamponEvenements _t;
    public CapteurTransactions(TamponEvenements t) => _t = t;

    public override void TransactionCommitted(DbTransaction tr, TransactionEndEventData d) => _t.Vider();
    public override Task TransactionCommittedAsync(DbTransaction tr, TransactionEndEventData d, CancellationToken ct = default) { _t.Vider(); return Task.CompletedTask; }
    public override void TransactionRolledBack(DbTransaction tr, TransactionEndEventData d) => _t.Annule();
    public override Task TransactionRolledBackAsync(DbTransaction tr, TransactionEndEventData d, CancellationToken ct = default) { _t.Annule(); return Task.CompletedTask; }
}

/// <summary>Ce que le navigateur reçoit (cloche, page, temps réel).</summary>
public record NotificationDto(long Id, string Categorie, string Titre, string Message, string Lien, string Icone, DateTime Date, bool Lue)
{
    public static NotificationDto De(Notification n) =>
        new(n.Id, n.Categorie.ToString(), n.Titre, n.Message, $"/Notifications/Ouvrir/{n.Id}", n.Icone, DateTime.SpecifyKind(n.Date, DateTimeKind.Utc), n.Lue);
}

public record NouveauteDto(int Id, string Nom, string Marque, decimal Prix, decimal? PrixAvant, string? Image, string Lien, DateTime Date);

/// <summary>Écrit les notifications (un exemplaire par destinataire) et les pousse en temps réel.</summary>
public class ServiceNotifications
{
    private readonly TechStoreDbContext _db;
    private readonly UserManager<Utilisateur> _users;
    private readonly IHubContext<NotificationsHub> _hub;

    public ServiceNotifications(TechStoreDbContext db, UserManager<Utilisateur> users, IHubContext<NotificationsHub> hub)
    {
        _db = db; _users = users; _hub = hub;
    }

    public async Task EnvoyerAsync(IEnumerable<string> destinataires, CategorieNotification cat, string titre, string message, string? lien, string icone)
    {
        var liste = destinataires.Distinct().Select(id => new Notification
        {
            UtilisateurId = id, Categorie = cat, Icone = icone,
            Titre = titre.Length > 120 ? titre[..117] + "…" : titre,
            Message = message.Length > 400 ? message[..397] + "…" : message,
            Lien = lien is not null && lien.StartsWith('/') && !lien.StartsWith("//") ? lien : null
        }).ToList();
        if (liste.Count == 0) return;
        _db.Notifications.AddRange(liste);
        await _db.SaveChangesAsync();
        foreach (var n in liste)
            await _hub.Clients.User(n.UtilisateurId).SendAsync("notification", NotificationDto.De(n));
    }

    public async Task<List<string>> AdminsAsync() =>
        (await _users.GetUsersInRoleAsync(Roles.Administrateur)).Where(u => !(u.LockoutEnd > DateTimeOffset.UtcNow.AddYears(10))).Select(u => u.Id).ToList();

    public async Task AuxAdminsAsync(CategorieNotification cat, string titre, string message, string? lien, string icone) =>
        await EnvoyerAsync(await AdminsAsync(), cat, titre, message, lien, icone);

    /// <summary>Clients (hors administrateurs et comptes suspendus) qui acceptent cette famille de notifications.</summary>
    public async Task<List<string>> ClientsAsync(Func<IQueryable<Utilisateur>, IQueryable<Utilisateur>> preference)
    {
        var admins = (await _users.GetUsersInRoleAsync(Roles.Administrateur)).Select(u => u.Id).ToList();
        var seuil = DateTimeOffset.UtcNow.AddYears(10);
        // LockoutEnd est NULL pour un compte jamais bloqué : la comparaison doit le traiter explicitement en SQL.
        return await preference(_db.Users.Where(u => !admins.Contains(u.Id) && (u.LockoutEnd == null || u.LockoutEnd <= seuil))).Select(u => u.Id).ToListAsync();
    }

    public Task DiffuserNouveauteAsync(NouveauteDto n) => _hub.Clients.All.SendAsync("nouveaute", n);
}

/// <summary>
/// Tâche de fond : traduit les événements en notifications (règles par acteur), puis surveille toutes les 30 s
/// les niveaux de stock, les produits suivis par les clients et les nouvelles mises en ligne.
/// </summary>
public class NotificationsWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly IFileNotifications _file;
    private readonly ILogger<NotificationsWorker> _log;
    private DateTime _derniereVeille = DateTime.UtcNow;
    private DateTime _dernierMenage = DateTime.MinValue;

    public NotificationsWorker(IServiceScopeFactory scopes, IFileNotifications file, ILogger<NotificationsWorker> log)
    {
        _scopes = scopes; _file = file; _log = log;
    }

    protected override Task ExecuteAsync(CancellationToken ct) => Task.WhenAll(TraiterEvenementsAsync(ct), VeillerAsync(ct));

    private async Task TraiterEvenementsAsync(CancellationToken ct)
    {
        await foreach (var ev in _file.LireAsync(ct))
        {
            try
            {
                using var scope = _scopes.CreateScope();
                await TraiterAsync(ev, scope.ServiceProvider);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _log.LogWarning(ex, "Notification non envoyée pour {Evenement}", ev);
            }
        }
    }

    private static string Fiche(int commandeId) => $"/Commande/Details/{commandeId}";

    private static async Task TraiterAsync(EvenementNotif ev, IServiceProvider sp)
    {
        var db = sp.GetRequiredService<TechStoreDbContext>();
        var n = sp.GetRequiredService<ServiceNotifications>();

        async Task<Commande?> Cmd(int id) => await db.Commandes.AsNoTracking().Include(c => c.Utilisateur).Include(c => c.Paiement).FirstOrDefaultAsync(c => c.Id == id);

        switch (ev)
        {
            case EvtNouvelleCommande e when await Cmd(e.CommandeId) is { } c:
                if (c.Statut == StatutCommande.AttentePaiement)
                {
                    await n.EnvoyerAsync(new[] { c.UtilisateurId }, CategorieNotification.Commande, $"Commande {c.Numero} en attente de paiement",
                        $"Total {c.Total.Mad()}. Finalisez le paiement par carte pour la confirmer.", Fiche(c.Id), "credit-card");
                    break;   // l'administrateur est prévenu quand le paiement est accepté
                }
                await n.EnvoyerAsync(new[] { c.UtilisateurId }, CategorieNotification.Commande, $"Commande {c.Numero} enregistrée",
                    $"Total {c.Total.Mad()}, paiement à la livraison. Vous serez prévenu à chaque étape.", Fiche(c.Id), "package");
                await n.AuxAdminsAsync(CategorieNotification.Vente, $"Nouvelle commande {c.Numero}",
                    $"{c.Utilisateur?.NomComplet} · {c.VilleLivraison} · {c.Total.Mad()} · paiement à la livraison", Fiche(c.Id), "shopping-bag");
                break;

            case EvtStatutCommande e when await Cmd(e.CommandeId) is { } c:
                if (e.Nouveau == StatutCommande.AttentePaiement) break;
                if (e.Ancien == StatutCommande.AttentePaiement && e.Nouveau == StatutCommande.Confirmee) break;   // couvert par « paiement accepté »
                var (titre, texte, icone) = e.Nouveau switch
                {
                    StatutCommande.Confirmee => ($"Commande {c.Numero} confirmée", "Elle va être préparée.", "circle-check"),
                    StatutCommande.EnPreparation => ($"Commande {c.Numero} en préparation", "Nous préparons vos articles.", "package-open"),
                    StatutCommande.Expediee => ($"Commande {c.Numero} expédiée",
                        c.NumeroSuivi is null ? "Elle est en route vers vous." : $"{c.Transporteur} · suivi {c.NumeroSuivi}", "truck"),
                    StatutCommande.Livree => ($"Commande {c.Numero} livrée", "Merci pour votre confiance !", "package-check"),
                    StatutCommande.Annulee => ($"Commande {c.Numero} annulée",
                        c.Paiement?.Statut == StatutPaiement.Rembourse ? "Le paiement a été remboursé." : "Les articles ont été remis en stock.", "circle-x"),
                    _ => ("", "", "")
                };
                if (titre.Length > 0)
                    await n.EnvoyerAsync(new[] { c.UtilisateurId }, CategorieNotification.Commande, titre, texte, Fiche(c.Id), icone);
                if (e.Nouveau == StatutCommande.Annulee && e.Par != Acteur.Admin)
                    await n.AuxAdminsAsync(CategorieNotification.Vente, $"Commande {c.Numero} annulée",
                        (e.Par == Acteur.Client ? "Annulée par le client" : "Annulée automatiquement (paiement non abouti)") + $" · {c.Total.Mad()}", Fiche(c.Id), "circle-x");
                break;

            case EvtPaiement e when await Cmd(e.CommandeId) is { } c:
                var carte = c.Paiement?.Mode == ModePaiement.Carte;
                switch (e.Nouveau)
                {
                    case StatutPaiement.Accepte when carte:
                        await n.EnvoyerAsync(new[] { c.UtilisateurId }, CategorieNotification.Commande, $"Paiement accepté · commande {c.Numero}",
                            $"{c.Total.Mad()} payés par carte. Votre commande est confirmée.", Fiche(c.Id), "circle-check");
                        await n.AuxAdminsAsync(CategorieNotification.Vente, $"Nouvelle commande payée {c.Numero}",
                            $"{c.Utilisateur?.NomComplet} · {c.VilleLivraison} · {c.Total.Mad()} par carte", Fiche(c.Id), "credit-card");
                        break;
                    case StatutPaiement.Refuse:
                        await n.EnvoyerAsync(new[] { c.UtilisateurId }, CategorieNotification.Commande, $"Paiement refusé · commande {c.Numero}",
                            "Le paiement n'a pas abouti. Vous pouvez réessayer depuis la commande.", Fiche(c.Id), "triangle-alert");
                        if (e.Par != Acteur.Admin)
                            await n.AuxAdminsAsync(CategorieNotification.Vente, $"Paiement refusé {c.Numero}", $"{c.Utilisateur?.NomComplet} · {c.Total.Mad()}", Fiche(c.Id), "triangle-alert");
                        break;
                    case StatutPaiement.Rembourse:
                        await n.EnvoyerAsync(new[] { c.UtilisateurId }, CategorieNotification.Commande, $"Remboursement · commande {c.Numero}",
                            $"{c.Total.Mad()} remboursés sur votre carte (quelques jours selon votre banque).", Fiche(c.Id), "rotate-ccw");
                        if (e.Par != Acteur.Admin)
                            await n.AuxAdminsAsync(CategorieNotification.Vente, $"Remboursement {c.Numero}", $"{c.Total.Mad()} remboursés (hors back-office)", Fiche(c.Id), "rotate-ccw");
                        break;
                }
                break;

            case EvtSuivi e when await Cmd(e.CommandeId) is { } c && c.Statut != StatutCommande.Annulee:
                await n.EnvoyerAsync(new[] { c.UtilisateurId }, CategorieNotification.Commande, $"Suivi de la commande {c.Numero}",
                    $"{c.Transporteur ?? "Transporteur"} · numéro de suivi {c.NumeroSuivi}", Fiche(c.Id), "truck");
                break;

            case EvtCodePromo e when await db.CodesPromo.AsNoTracking().FirstOrDefaultAsync(x => x.Id == e.CodePromoId) is { Actif: true } cp
                                     && (cp.DateFin is null || cp.DateFin > DateTime.UtcNow):
                var clients = await n.ClientsAsync(q => q.Where(u => u.NotifPromotions));
                var quand = cp.DateDebut > DateTime.UtcNow ? $" À partir du {cp.DateDebut.Value.ToLocalTime():dd/MM}." : "";
                var fin = cp.DateFin is { } df ? $" Jusqu'au {df.ToLocalTime().AddSeconds(-1):dd/MM}." : "";
                var min = cp.MontantMinimum > 0 ? $" Dès {cp.MontantMinimum.Mad()} d'achat." : "";
                await n.EnvoyerAsync(clients, CategorieNotification.Promotion, $"Code promo {cp.Code}", $"{cp.Libelle}.{min}{quand}{fin}", "/catalogue", "ticket-percent");
                break;

            case EvtMessageContact e when await db.MessagesContact.AsNoTracking().Include(m => m.Commande).FirstOrDefaultAsync(m => m.Id == e.MessageId) is { } m:
                await n.AuxAdminsAsync(CategorieNotification.Contact, $"Nouveau message : {m.Sujet.Libelle()}",
                    $"{m.Nom}{(m.UtilisateurId is null ? " (visiteur)" : "")}{(m.Commande is null ? "" : $" · commande {m.Commande.Numero}")} : « {(m.Texte.Length > 90 ? m.Texte[..90] + "…" : m.Texte)} »",
                    $"/AdminMessages/Details/{m.Id}", "mail");
                break;

            case EvtReponseContact e when await db.MessagesContact.AsNoTracking().FirstOrDefaultAsync(m => m.Id == e.MessageId) is { UtilisateurId: not null } m:
                await n.EnvoyerAsync(new[] { m.UtilisateurId }, CategorieNotification.Message, "Réponse du service client",
                    $"{m.Sujet.Libelle()} : « {(m.Reponse!.Length > 120 ? m.Reponse[..120] + "…" : m.Reponse)} »", "/contact#mes-messages", "message-square-reply");
                break;

            case EvtCompte e when await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == e.UtilisateurId) is { } u:
                var lienCompte = $"/AdminClients/Details/{u.Id}";
                switch (e.Action)
                {
                    case ActionCompte.Inscription:
                        await n.AuxAdminsAsync(CategorieNotification.Client, $"Nouveau client : {u.NomComplet}", u.Ville is null ? "Compte créé." : $"Compte créé · {u.Ville}", lienCompte, "user-plus");
                        break;
                    case ActionCompte.AdminCree:
                        await n.AuxAdminsAsync(CategorieNotification.Securite, $"Nouvel administrateur : {u.NomComplet}", $"Créé par {e.Auteur}. Accès complet au back-office.", lienCompte, "shield-alert");
                        break;
                    case ActionCompte.Suspendu:
                        await n.AuxAdminsAsync(CategorieNotification.Securite, $"Compte suspendu : {u.NomComplet}", $"Par {e.Auteur}.", lienCompte, "user-x");
                        break;
                    case ActionCompte.Reactive:
                        await n.AuxAdminsAsync(CategorieNotification.Securite, $"Compte réactivé : {u.NomComplet}", $"Par {e.Auteur}.", lienCompte, "user-check");
                        break;
                }
                break;
        }
    }

    private async Task VeillerAsync(CancellationToken ct)
    {
        using var minuterie = new PeriodicTimer(TimeSpan.FromSeconds(30));
        do
        {
            try
            {
                using var scope = _scopes.CreateScope();
                await VeilleAsync(scope.ServiceProvider, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _log.LogWarning(ex, "Veille des notifications interrompue");
            }
        } while (await minuterie.WaitForNextTickAsync(ct));
    }

    private async Task VeilleAsync(IServiceProvider sp, CancellationToken ct)
    {
        var db = sp.GetRequiredService<TechStoreDbContext>();
        var n = sp.GetRequiredService<ServiceNotifications>();
        var maintenant = DateTime.UtcNow;

        // 1. Administrateurs : stock faible / rupture, signalé une fois par passage de seuil (remis à zéro au réapprovisionnement).
        var stocks = await db.Produits.Where(p => p.Actif &&
                (p.Stock == 0 ? 2 : p.Stock <= p.SeuilAlerte ? 1 : 0) != p.NiveauAlerteStock).ToListAsync(ct);
        foreach (var p in stocks)
        {
            var niveau = p.Stock == 0 ? 2 : p.Stock <= p.SeuilAlerte ? 1 : 0;
            if (niveau > p.NiveauAlerteStock)
                await n.AuxAdminsAsync(CategorieNotification.Stock,
                    niveau == 2 ? $"Rupture de stock : {p.Nom}" : $"Stock faible : {p.Nom}",
                    niveau == 2 ? $"{p.Reference} n'est plus disponible à la vente." : $"{p.Stock} unité(s) restante(s), seuil d'alerte {p.SeuilAlerte}.",
                    "/AdminStock", niveau == 2 ? "package-x" : "triangle-alert");
            p.NiveauAlerteStock = niveau;
        }
        if (stocks.Count > 0) await db.SaveChangesAsync(ct);

        // 2. Clients : produits suivis (retour en stock, baisse de prix), si la préférence « Alertes produits » est active.
        var alertes = await db.AlertesProduit.Include(a => a.Produit)
            .Where(a => a.DateDeclenchement == null && a.Produit!.Actif && db.Users.Any(u => u.Id == a.UtilisateurId && u.NotifAlertes))
            .ToListAsync(ct);
        foreach (var a in alertes)
        {
            var p = a.Produit!;
            if (a.Type == TypeAlerte.RetourStock && p.Stock > 0)
            {
                await n.EnvoyerAsync(new[] { a.UtilisateurId }, CategorieNotification.Alerte, $"De retour en stock : {p.Nom}",
                    $"{p.Stock} disponible(s) à {p.PrixActuel.Mad()}.", $"/catalogue/{p.Id}", "package-check");
                a.DateDeclenchement = maintenant;
            }
            else if (a.Type == TypeAlerte.BaissePrix && a.PrixReference is { } avant && p.PrixActuel < avant)
            {
                var pct = (int)Math.Round((1 - p.PrixActuel / avant) * 100);
                await n.EnvoyerAsync(new[] { a.UtilisateurId }, CategorieNotification.Alerte, $"Baisse de prix : {p.Nom}",
                    $"{avant.Mad()} → {p.PrixActuel.Mad()} (−{pct} %)" + (p.EnPromo && p.PromoFin is { } f ? $", jusqu'au {f.ToLocalTime().AddSeconds(-1):dd/MM}." : "."),
                    $"/catalogue/{p.Id}", "trending-down");
                a.DateDeclenchement = maintenant;
            }
        }
        if (alertes.Any(a => a.DateDeclenchement is not null)) await db.SaveChangesAsync(ct);

        // 3. Tout le monde (visiteurs compris) : produits mis en ligne depuis la dernière veille.
        var depuis = _derniereVeille;
        _derniereVeille = maintenant;
        var nouveaux = await db.Produits.AsNoTracking().Where(p => p.Actif && p.DatePublication > depuis && p.DatePublication <= maintenant)
            .OrderBy(p => p.DatePublication).Take(10).ToListAsync(ct);
        foreach (var p in nouveaux) await n.DiffuserNouveauteAsync(VersNouveaute(p));

        // 4. Ménage quotidien : notifications lues de plus de 90 jours.
        if (maintenant - _dernierMenage > TimeSpan.FromHours(24))
        {
            _dernierMenage = maintenant;
            var limite = maintenant.AddDays(-90);
            await db.Notifications.Where(x => x.Lue && x.Date < limite).ExecuteDeleteAsync(ct);
            var unAn = maintenant.AddYears(-1);   // messages de contact : conservés 1 an après la réponse (politique de confidentialité)
            await db.MessagesContact.Where(m => m.Statut == StatutMessage.Traite && (m.DateReponse ?? m.Date) < unAn).ExecuteDeleteAsync(ct);
        }
    }

    public static NouveauteDto VersNouveaute(Produit p) =>
        new(p.Id, p.Nom, p.Marque, p.PrixActuel, p.EnPromo ? p.Prix : null, p.ImageUrl, $"/catalogue/{p.Id}", DateTime.SpecifyKind(p.DatePublication ?? p.DateCreation, DateTimeKind.Utc));
}
