# TechStore — boutique de matériel informatique

Catalogue, comparateur, panier, commande, espace client, configurateur PC avec vérification de compatibilité et administration (produits, stock, commandes, tableau de bord). ASP.NET Core MVC 8, Entity Framework Core, SQL Server.

## Prérequis

- .NET SDK 8 (LTS)
- SQL Server LocalDB (`(localdb)\MSSQLLocalDB`, installé avec Visual Studio ou SQL Server Express)
- Outil EF Core (facultatif, pour gérer les migrations) : `dotnet tool install --global dotnet-ef --version 8.0.11`
- Accès Internet au premier démarrage, pour importer les photos des produits (voir plus bas)

## Lancer le site

```powershell
dotnet run --launch-profile http
```

Puis ouvrir http://localhost:5037.

Au premier démarrage, `SeedData` applique les migrations, crée la base `TechStoreDb`, les rôles, deux comptes, 10 catégories, 37 produits et quelques commandes d'exemple.

Pour recréer la base de zéro :

```powershell
dotnet ef database drop --force
```

```powershell
dotnet ef database update
```

## Comptes (environnement local uniquement)

| Rôle | E-mail | Mot de passe |
|---|---|---|
| Administrateur | admin@techstore.ma | Admin#2027 |
| Client | client@techstore.ma | Client#2027 |

Ces identifiants sont définis dans `appsettings.json` (section `DemoAccounts`). À changer, ou à déplacer dans les *user secrets*, avant toute mise en ligne.

## Rôles et permissions

| Fonction | Visiteur | Client | Administrateur |
|---|---|---|---|
| Catalogue, recherche, fiches, comparateur, configurateur PC | Oui | Oui | Oui |
| Panier | Oui (cookie) | Oui | Oui |
| Créer un compte, se connecter | Oui | — | — |
| Passer commande (paiement à la livraison ou par carte via Stripe) | — | Oui | Oui |
| Reprendre un paiement par carte en attente | — | Oui (ses commandes) | Oui (ses commandes) |
| Suivre ses commandes, récapitulatif PDF | — | Oui (ses commandes uniquement) | Oui (toutes) |
| Annuler une commande non expédiée (remboursement automatique si payée par carte) | — | Oui (ses commandes) | Oui |
| Gérer produits, photos, stock | — | — | Oui |
| Changer le statut des commandes, tableau de bord | — | — | Oui |
| Rembourser un paiement par carte | — | — | Oui |
| Historique des transactions (onglet Paiements) | — | — | Oui |

Le contrôle est fait côté serveur (`[Authorize(Roles = …)]` et vérification du propriétaire de chaque commande).

## Photos des produits (API Wikimedia Commons)

- `Services/PhotoProduitService.cs` interroge l'API publique de Wikimedia Commons (sans clé), télécharge une vignette de 960 px et l'enregistre dans `wwwroot/img/produits/`. L'auteur, la licence et la page source sont stockés sur le produit et affichés sur la fiche produit et sur `/licences`.
- Au démarrage, `SynchronisationPhotosService` complète en arrière-plan les produits sans photo, à partir du choix fait dans `Data/PhotosCatalogue.cs`. Sans Internet, le site fonctionne : l'icône de la catégorie est affichée et l'import est retenté au démarrage suivant.
- Dans l'administration (modifier un produit), on peut importer une autre photo Commons (mots-clés ou titre « File:… ») ou envoyer sa propre image (JPEG, PNG ou WebP, 3 Mo maximum, format vérifié d'après le contenu du fichier).
- Les visiteurs ne contactent jamais Wikimedia : toutes les images sont servies par le site.

## Paiement par carte (Stripe, mode test)

**Sans clé Stripe (développement)** : une banque de démonstration intégrée prend le relais. Elle accepte uniquement les cartes de test (`4242 4242 4242 4242`, `5555 5555 5555 4444`, `4000 0025 0000 3155` avec 3-D Secure simulé, `4000 0000 0000 0002` refusée, `4000 0000 0000 9995` provision insuffisante), ne conserve que la marque et les 4 derniers chiffres, et gère paiement, remboursement et historique comme Stripe. Elle est désactivée automatiquement hors environnement Development. Dès qu'une clé `sk_test_` est enregistrée, Stripe est utilisé.

Le client est redirigé vers la page de paiement hébergée par Stripe (Checkout) : le numéro de carte n'est jamais saisi ni stocké sur TechStore. Sans clés Stripe, le site fonctionne et propose seulement le paiement à la livraison.

1. Créer un compte gratuit sur https://dashboard.stripe.com/register (le mode test ne débite jamais d'argent réel). Le Maroc n'est pas proposé à l'inscription : choisir un autre pays suffit pour le mode test.
2. Copier la **clé secrète de test** (`sk_test_…`) depuis Développeurs > Clés API, puis l'enregistrer hors du code, dans le dossier du projet :

```powershell
dotnet user-secrets set "Stripe:SecretKey" "sk_test_VOTRE_CLE"
```

3. Webhook en local : installer la Stripe CLI (https://docs.stripe.com/stripe-cli), puis :

```powershell
stripe login
```

```powershell
stripe listen --forward-to http://localhost:5037/paiement/webhook
```

Copier le secret affiché (`whsec_…`) :

```powershell
dotnet user-secrets set "Stripe:WebhookSecret" "whsec_VOTRE_SECRET"
```

4. Relancer le site. Carte de test : `4242 4242 4242 4242`, date future, CVC quelconque. Carte avec 3-D Secure : `4000 0025 0000 3155`. Carte refusée : `4000 0000 0000 0002`.

Fonctionnement :

- La commande par carte est créée « Paiement en attente », le stock est réservé 30 minutes. Elle n'est confirmée qu'après vérification chez Stripe (montant, devise MAD, numéro de commande), par la page de retour ou par le webhook. Le premier des deux confirme, l'autre ne fait rien.
- Sans paiement, la session Stripe expire : la commande est annulée et le stock libéré (webhook, et contrôle automatique toutes les 5 minutes si le webhook n'arrive pas).
- Remboursement : bouton « Rembourser » sur la page d'une commande (administrateur). Avant expédition, la commande est annulée et le stock réintégré ; après expédition, seul le paiement est remboursé. Un client qui annule une commande payée est remboursé automatiquement.
- Historique : onglet **Paiements** de l'administration (chaque opération, son montant, sa référence Stripe et son origine).

Contraintes de sécurité appliquées :

- Clés uniquement dans les user-secrets ou des variables d'environnement (`Stripe__SecretKey`) ; une clé `sk_live_` est refusée au démarrage.
- Montants calculés par le serveur à partir de la commande enregistrée, jamais envoyés par le navigateur ; contrôle du montant renvoyé par Stripe.
- Webhook : signature HMAC-SHA256 vérifiée avec une tolérance de 5 minutes (anti-rejeu), taille limitée à 64 Ko, chaque événement traité une seule fois (index unique sur son identifiant), session relue chez Stripe avant toute action.
- Clés d'idempotence sur la création de session et le remboursement (pas de double paiement ni de double remboursement).
- Seules données envoyées à Stripe : numéro de commande, articles, montant. Redirection acceptée uniquement vers `https://checkout.stripe.com` ; la CSP autorise ce seul domaine en `form-action`.
- Adresses de retour construites depuis `Stripe:UrlSite` (configuration), pas depuis l'en-tête Host de la requête.

## Sécurité et confidentialité

- Identity : mots de passe hachés, verrouillage 15 min après 5 échecs, e-mail unique.
- Limite de 10 envois par minute et par adresse IP sur la connexion et l'inscription (réponse 429).
- Anti-CSRF automatique sur tous les POST ; cookies de session, anti-CSRF et panier en `HttpOnly`, `Secure`, `SameSite`.
- En-têtes : Content-Security-Policy avec nonce (aucun script tiers ni gestionnaire `onclick` en ligne), `X-Frame-Options: DENY`, `X-Content-Type-Options: nosniff`, `Referrer-Policy`, `Permissions-Policy`, `Cross-Origin-Opener-Policy`, `Cache-Control: no-store` sur les pages personnelles.
- HTTPS forcé et HSTS (1 an) hors développement ; en-tête `Server` masqué ; pages d'erreur sans pile d'exécution.
- TechStore ne demande ni ne stocke aucune donnée de carte (saisie sur la page Stripe). Polices, bibliothèques et images sont hébergées par le site : le navigateur ne charge aucune ressource externe (seule la page de paiement Stripe est sur un autre domaine).

## Architecture

```
Controllers/   Home, Produit, Panier, Commande, Compte, Configuration, Admin, AdminProduits, AdminCommandes
Models/        Entités (Produit, Categorie, Panier, Commande, Paiement, ConfigurationPC…) et énumérations
ViewModels/    Modèles de saisie et d'affichage (validation par attributs)
Services/      PanierService, StockService, CommandeService, CompatibiliteService, PhotoProduitService, PaiementStripeService
Data/          TechStoreDbContext, SeedData, PhotosCatalogue
Infrastructure/ Libellés et formats (MAD), nonce CSP
Migrations/    InitialCreate, PhotosProduits, PaiementsStripe
Views/         Razor : layout, partials, une vue par écran
wwwroot/       css/site.css, js/site.js, lib/ (bibliothèques hébergées), fonts/, img/produits/
```

Points clés :

- `CommandeService.ConfirmerAsync` recalcule les prix côté serveur dans une transaction ; `StockService` décrémente avec un `ExecuteUpdateAsync` conditionnel (`WHERE Stock >= quantité`) : pas de stock négatif, même avec deux commandes simultanées.
- Les transitions de statut de commande sont contrôlées ; l'annulation réintègre le stock une seule fois.
- Un produit n'est jamais supprimé : il est désactivé, l'historique des commandes reste intact.

## Bibliothèques front (hébergées dans `wwwroot/lib`)

| Bibliothèque | Version | Licence |
|---|---|---|
| Stripe.net (serveur) | 53.2.1 | Apache-2.0 |
| three.js | r187 | MIT |
| Apache ECharts | 5.6.0 | Apache-2.0 |
| Lucide | 0.469.0 | ISC |
| Bootstrap (grille) | 5.3 | MIT |
| jQuery / jQuery Validation / Unobtrusive | 3.7 / 1.21 / 4.0 | MIT |
| Inter, Space Grotesk, JetBrains Mono | — | SIL OFL 1.1 |

La liste, ainsi que les crédits des photos, est affichée sur `/licences`.
