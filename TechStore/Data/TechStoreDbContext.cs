using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TechStore.Models;

namespace TechStore.Data;

/// <summary>
/// Contexte EF Core (Code First — TP 6). Hérite d'IdentityDbContext pour les comptes et rôles.
/// Les relations, index et contraintes du tableau 6 du rapport sont configurés ici (Fluent API).
/// </summary>
public class TechStoreDbContext : IdentityDbContext<Utilisateur>
{
    public TechStoreDbContext(DbContextOptions<TechStoreDbContext> options) : base(options) { }

    public DbSet<Categorie> Categories => Set<Categorie>();
    public DbSet<Produit> Produits => Set<Produit>();
    public DbSet<Panier> Paniers => Set<Panier>();
    public DbSet<LignePanier> LignesPanier => Set<LignePanier>();
    public DbSet<Commande> Commandes => Set<Commande>();
    public DbSet<LigneCommande> LignesCommande => Set<LigneCommande>();
    public DbSet<Paiement> Paiements => Set<Paiement>();
    public DbSet<TransactionPaiement> TransactionsPaiement => Set<TransactionPaiement>();
    public DbSet<ConfigurationPC> ConfigurationsPC => Set<ConfigurationPC>();
    public DbSet<LigneConfiguration> LignesConfiguration => Set<LigneConfiguration>();
    public DbSet<PhotoProduit> PhotosProduit => Set<PhotoProduit>();
    public DbSet<MouvementStock> MouvementsStock => Set<MouvementStock>();
    public DbSet<NoteCommande> NotesCommande => Set<NoteCommande>();
    public DbSet<CodePromo> CodesPromo => Set<CodePromo>();
    public DbSet<JournalActivite> Journal => Set<JournalActivite>();
    public DbSet<ParametreSite> ParametresSite => Set<ParametreSite>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AlerteProduit> AlertesProduit => Set<AlerteProduit>();
    public DbSet<AbonneNewsletter> AbonnesNewsletter => Set<AbonneNewsletter>();
    public DbSet<MessageContact> MessagesContact => Set<MessageContact>();

    /// <summary>La date de publication est posée la première fois qu'un produit devient visible, quel que soit le chemin (fiche, action groupée, import).</summary>
    private void DaterPublications()
    {
        foreach (var e in ChangeTracker.Entries<Produit>())
            if (e.State is EntityState.Added or EntityState.Modified && e.Entity.Actif && e.Entity.DatePublication is null)
                e.Entity.DatePublication = DateTime.UtcNow;
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess) { DaterPublications(); return base.SaveChanges(acceptAllChangesOnSuccess); }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default)
    {
        DaterPublications();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<Categorie>(e =>
        {
            e.HasIndex(c => c.Slug).IsUnique();
        });

        b.Entity<Produit>(e =>
        {
            e.Property(p => p.Prix).HasPrecision(12, 2);          // 9.2 — décimal de précision explicite
            e.Property(p => p.PrixPromo).HasPrecision(12, 2);
            e.HasIndex(p => p.Reference).IsUnique();               // référence unique
            e.HasIndex(p => new { p.CategorieId, p.Actif });       // filtres du catalogue
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Produit_Prix", "[Prix] > 0");    // RG02
                t.HasCheckConstraint("CK_Produit_Stock", "[Stock] >= 0"); // RG02 + T09 : jamais de stock négatif
                t.HasCheckConstraint("CK_Produit_PrixPromo", "[PrixPromo] IS NULL OR ([PrixPromo] > 0 AND [PrixPromo] < [Prix])");
            });
            e.HasOne(p => p.Categorie).WithMany(c => c.Produits)
             .HasForeignKey(p => p.CategorieId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Panier>(e =>
        {
            e.HasIndex(p => p.UtilisateurId);
            e.HasIndex(p => p.CleAnonyme);
            e.HasOne(p => p.Utilisateur).WithMany().HasForeignKey(p => p.UtilisateurId)
             .OnDelete(DeleteBehavior.Cascade).IsRequired(false);
        });

        b.Entity<LignePanier>(e =>
        {
            e.HasIndex(l => new { l.PanierId, l.ProduitId }).IsUnique(); // unicité panier/produit
            e.ToTable(t => t.HasCheckConstraint("CK_LignePanier_Quantite", "[Quantite] > 0"));
            e.HasOne(l => l.Panier).WithMany(p => p.Lignes).HasForeignKey(l => l.PanierId)
             .OnDelete(DeleteBehavior.Cascade);                         // composition
            e.HasOne(l => l.Produit).WithMany().HasForeignKey(l => l.ProduitId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Commande>(e =>
        {
            e.Property(c => c.Total).HasPrecision(12, 2);
            e.Property(c => c.FraisLivraison).HasPrecision(12, 2);
            e.Property(c => c.Remise).HasPrecision(12, 2);
            e.HasIndex(c => c.Numero).IsUnique();
            e.HasIndex(c => new { c.UtilisateurId, c.Date });
            e.HasOne(c => c.Utilisateur).WithMany(u => u.Commandes).HasForeignKey(c => c.UtilisateurId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<LigneCommande>(e =>
        {
            e.Property(l => l.PrixUnitaire).HasPrecision(12, 2);
            e.HasOne(l => l.Commande).WithMany(c => c.Lignes).HasForeignKey(l => l.CommandeId)
             .OnDelete(DeleteBehavior.Cascade);                         // composition 1..*
            e.HasOne(l => l.Produit).WithMany().HasForeignKey(l => l.ProduitId)
             .OnDelete(DeleteBehavior.Restrict);                        // 9.1 — pas de suppression d'un produit commandé
        });

        b.Entity<Paiement>(e =>
        {
            e.HasIndex(p => p.CommandeId).IsUnique();                   // FK unique : 1 paiement par commande
            e.HasOne(p => p.Commande).WithOne(c => c.Paiement)
             .HasForeignKey<Paiement>(p => p.CommandeId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Paiement>(e =>
        {
            e.HasIndex(p => p.StripeSessionId).IsUnique().HasFilter("[StripeSessionId] IS NOT NULL");
        });

        b.Entity<TransactionPaiement>(e =>
        {
            e.Property(t => t.Montant).HasPrecision(12, 2);
            // Un événement Stripe n'est traité qu'une seule fois (rejeu ou double livraison du webhook).
            e.HasIndex(t => t.EvenementStripeId).IsUnique().HasFilter("[EvenementStripeId] IS NOT NULL");
            e.HasIndex(t => t.Date);
            e.HasOne(t => t.Paiement).WithMany(p => p.Transactions).HasForeignKey(t => t.PaiementId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<PhotoProduit>(e =>
        {
            e.HasIndex(p => new { p.ProduitId, p.Ordre });
            e.HasOne(p => p.Produit).WithMany(p => p.Photos).HasForeignKey(p => p.ProduitId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<MouvementStock>(e =>
        {
            e.HasIndex(m => new { m.ProduitId, m.Date });
            e.HasIndex(m => m.Date);
            e.HasOne(m => m.Produit).WithMany().HasForeignKey(m => m.ProduitId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<NoteCommande>(e =>
        {
            e.HasOne(n => n.Commande).WithMany(c => c.Notes).HasForeignKey(n => n.CommandeId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<CodePromo>(e =>
        {
            e.HasIndex(c => c.Code).IsUnique();
            e.Property(c => c.Valeur).HasPrecision(12, 2);
            e.Property(c => c.MontantMinimum).HasPrecision(12, 2);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_CodePromo_Valeur", "[Valeur] > 0");
                t.HasCheckConstraint("CK_CodePromo_Utilisations", "[UtilisationsMax] IS NULL OR [Utilisations] <= [UtilisationsMax]");
            });
        });

        b.Entity<JournalActivite>(e =>
        {
            e.HasIndex(j => j.Date);
            e.HasIndex(j => j.Action);
        });

        b.Entity<ConfigurationPC>(e =>
        {
            e.HasOne(c => c.Utilisateur).WithMany(u => u.Configurations).HasForeignKey(c => c.UtilisateurId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Notification>(e =>
        {
            e.HasOne(n => n.Utilisateur).WithMany().HasForeignKey(n => n.UtilisateurId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(n => new { n.UtilisateurId, n.Lue, n.Date });
        });
        b.Entity<AlerteProduit>(e =>
        {
            e.HasOne<Utilisateur>().WithMany().HasForeignKey(a => a.UtilisateurId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(a => a.Produit).WithMany().HasForeignKey(a => a.ProduitId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(a => new { a.UtilisateurId, a.ProduitId, a.Type }).IsUnique();
            e.HasIndex(a => new { a.DateDeclenchement, a.Type });
            e.Property(a => a.PrixReference).HasPrecision(18, 2);
        });
        b.Entity<AbonneNewsletter>(e =>
        {
            e.HasIndex(a => a.Email).IsUnique();
            e.HasIndex(a => a.Jeton).IsUnique();
        });
        b.Entity<Produit>().HasIndex(p => p.DatePublication);
        b.Entity<MessageContact>(e =>
        {
            e.HasOne(m => m.Utilisateur).WithMany().HasForeignKey(m => m.UtilisateurId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(m => m.Commande).WithMany().HasForeignKey(m => m.CommandeId).OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(m => new { m.Statut, m.Date });
            e.HasIndex(m => m.UtilisateurId);
        });

        b.Entity<LigneConfiguration>(e =>
        {
            e.HasOne(l => l.Configuration).WithMany(c => c.Lignes).HasForeignKey(l => l.ConfigurationPCId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(l => l.Produit).WithMany().HasForeignKey(l => l.ProduitId)
             .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
