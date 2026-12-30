# TechStore

Plateforme e-commerce de matériel informatique : catalogue, comparateur, panier, commande avec paiement à la livraison ou par carte (mode test), espace client, configurateur PC avec vérification de compatibilité, notifications en temps réel et administration complète.

Projet du module **Développement Web .NET**, EMSI Moulay Youssef, filière 4IIR, année universitaire 2026-2027.

## Réalisé par

| Membre | GitHub | Branche |
|---|---|---|
| Mohamed Elkouay | [@elkouaym](https://github.com/elkouaym) | `mohamed` |
| Ayoub Ezzir | [@ayoubezzir-ui](https://github.com/ayoubezzir-ui) | `ayoub` |
| Taha Essouibrat | [@tahaesss](https://github.com/tahaesss) | `taha` |

Encadré par **Pr. Youness Tabii**.

## Branches

- `main` : version stable et finale du projet.
- `mohamed` : branche de travail de Mohamed Elkouay.
- `ayoub` : branche de travail d'Ayoub Ezzir.
- `taha` : branche de travail de Taha Essouibrat.

## Technologies

ASP.NET Core MVC 8, C#, Entity Framework Core 8 (Code First), SQL Server, ASP.NET Core Identity, SignalR, three.js, Apache ECharts, Docker.

## Lancer avec Docker

Prérequis : Docker Desktop.

```bash
docker compose up --build
```

Puis ouvrir http://localhost:5037. Au premier démarrage, la base `TechStoreDb` est créée dans le conteneur SQL Server, avec les catégories, les produits et les comptes de démonstration. Les photos des produits sont importées depuis Wikimedia Commons (accès Internet nécessaire).

Pour tout arrêter :

```bash
docker compose down
```

Ajouter `-v` pour supprimer aussi la base de données.

Si un antivirus ou un proxy inspecte le HTTPS (erreur `NU1301` pendant `dotnet restore`), exporter son certificat racine au format PEM dans `docker/certs/` (extension `.crt`), puis relancer `docker compose up --build`. Ce dossier n'est pas versionné.

## Lancer sans Docker

Prérequis : .NET SDK 8 et SQL Server LocalDB (installé avec Visual Studio 2022 version 17.8 ou plus).

```bash
cd TechStore
dotnet run --launch-profile http
```

Puis ouvrir http://localhost:5037. Avec Visual Studio, ouvrir `TechStore/TechStore.sln` et lancer le profil **http**.

## Comptes de démonstration

Les comptes administrateur et client de test sont décrits dans [TechStore/README.md](TechStore/README.md). Ils ne servent qu'en local.

## Documentation

- [Rapport final (PDF)](docs/TechStore_Rapport_de_Projet_4IIR_EMSI_2026-2027.pdf)
- [Documentation technique de l'application](TechStore/README.md)
