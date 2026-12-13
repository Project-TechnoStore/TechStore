using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TechStore.Models;

namespace TechStore.Data;

/// <summary>
/// Données de démonstration (20.3) : rôles, comptes de test, catalogue fictif et quelques commandes.
/// Les prix sont fictifs, en MAD. Les identifiants des comptes de test sont dans le README.
/// </summary>
public static class SeedData
{
    public static async Task InitialiserAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TechStoreDbContext>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<Utilisateur>>();
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();

        await db.Database.MigrateAsync();

        foreach (var role in new[] { Roles.Administrateur, Roles.Client })
            if (!await roles.RoleExistsAsync(role))
                await roles.CreateAsync(new IdentityRole(role));

        var admin = await CreerUtilisateurAsync(users, config["DemoAccounts:AdminEmail"]!, config["DemoAccounts:AdminPassword"]!, "Administrateur TechStore", Roles.Administrateur);
        var client = await CreerUtilisateurAsync(users, config["DemoAccounts:ClientEmail"]!, config["DemoAccounts:ClientPassword"]!, "Client Démo", Roles.Client);

        if (!await db.Categories.AnyAsync())
        {
            await AjouterCatalogueAsync(db);
        }

        if (client is not null && !await db.Commandes.AnyAsync())
        {
            await AjouterCommandesDemoAsync(db, client.Id);
        }
    }

    private static async Task<Utilisateur?> CreerUtilisateurAsync(UserManager<Utilisateur> users, string email, string motDePasse, string nom, string role)
    {
        var u = await users.FindByEmailAsync(email);
        if (u is null)
        {
            u = new Utilisateur { UserName = email, Email = email, EmailConfirmed = true, NomComplet = nom, Ville = "Casablanca" };
            var r = await users.CreateAsync(u, motDePasse);
            if (!r.Succeeded) return null;
        }
        if (!await users.IsInRoleAsync(u, role)) await users.AddToRoleAsync(u, role);
        return u;
    }

    private static async Task AjouterCatalogueAsync(TechStoreDbContext db)
    {
        var cats = new Dictionary<string, Categorie>
        {
            ["portables"] = new() { Nom = "Ordinateurs portables", Slug = "portables", Icone = "laptop" },
            ["processeurs"] = new() { Nom = "Processeurs", Slug = "processeurs", Icone = "cpu" },
            ["cartes-meres"] = new() { Nom = "Cartes mères", Slug = "cartes-meres", Icone = "circuit-board" },
            ["memoire"] = new() { Nom = "Mémoire RAM", Slug = "memoire", Icone = "memory-stick" },
            ["cartes-graphiques"] = new() { Nom = "Cartes graphiques", Slug = "cartes-graphiques", Icone = "gauge" },
            ["stockage"] = new() { Nom = "Stockage", Slug = "stockage", Icone = "hard-drive" },
            ["alimentations"] = new() { Nom = "Alimentations", Slug = "alimentations", Icone = "plug-zap" },
            ["boitiers"] = new() { Nom = "Boîtiers", Slug = "boitiers", Icone = "box" },
            ["ecrans"] = new() { Nom = "Écrans", Slug = "ecrans", Icone = "monitor" },
            ["peripheriques"] = new() { Nom = "Périphériques", Slug = "peripheriques", Icone = "keyboard" },
        };
        db.Categories.AddRange(cats.Values);

        Produit P(string cat, string nom, string marque, string reference, decimal prix, int stock, string desc, string carac,
                  TypeComposant type = TypeComposant.Aucun, string? socket = null, string? mem = null, string? format = null,
                  string? formats = null, int? conso = null, int? puissance = null, bool vedette = false) => new()
        {
            Categorie = cats[cat], Nom = nom, Marque = marque, Reference = reference, Prix = prix, Stock = stock,
            Description = desc, Caracteristiques = carac, TypeComposant = type, Socket = socket, TypeMemoire = mem,
            FormatCarte = format, FormatsSupportes = formats, ConsommationW = conso, PuissanceW = puissance, EnVedette = vedette
        };

        db.Produits.AddRange(
            // Portables
            P("portables", "ROG Zephyrus G14 (2024)", "ASUS", "PC-ASU-G14", 21990, 6, "Portable 14\" OLED 120 Hz, Ryzen 9 et RTX 4060 dans un châssis aluminium de 1,5 kg.", "Écran: 14\" OLED 3K 120 Hz; Processeur: Ryzen 9 8945HS; Mémoire: 16 Go LPDDR5X; Stockage: 1 To NVMe; GPU: RTX 4060 8 Go; Poids: 1,5 kg", vedette: true),
            P("portables", "ThinkPad T14 Gen 5", "Lenovo", "PC-LEN-T14", 15490, 9, "Portable professionnel robuste, clavier de référence, sécurité matérielle et grande autonomie.", "Écran: 14\" WUXGA IPS; Processeur: Core Ultra 7 155U; Mémoire: 16 Go DDR5; Stockage: 512 Go NVMe; GPU: Intel Graphics; Poids: 1,3 kg"),
            P("portables", "MacBook Air 13\" M3", "Apple", "PC-APL-AIR13", 13990, 4, "Ultraportable silencieux sans ventilateur, puce M3 et jusqu'à 18 h d'autonomie.", "Écran: 13,6\" Liquid Retina; Processeur: Apple M3 8 cœurs; Mémoire: 8 Go unifiée; Stockage: 256 Go SSD; GPU: M3 8 cœurs; Poids: 1,24 kg", vedette: true),
            P("portables", "XPS 13 9340", "Dell", "PC-DEL-XPS13", 17990, 3, "Format compact premium, clavier sans bordure et écran InfinityEdge.", "Écran: 13,4\" FHD+ 120 Hz; Processeur: Core Ultra 7 155H; Mémoire: 16 Go LPDDR5X; Stockage: 512 Go NVMe; GPU: Intel Arc; Poids: 1,19 kg"),
            P("portables", "Victus 15", "HP", "PC-HP-VIC15", 8990, 12, "Portable gaming accessible pour étudiants : écran 144 Hz et RTX 3050.", "Écran: 15,6\" FHD 144 Hz; Processeur: Core i5-12450H; Mémoire: 16 Go DDR4; Stockage: 512 Go NVMe; GPU: RTX 3050 6 Go; Poids: 2,3 kg"),

            // Processeurs
            P("processeurs", "Ryzen 5 7600", "AMD", "CPU-AMD-7600", 2290, 15, "6 cœurs / 12 threads Zen 4, excellent rapport performance/prix sur AM5.", "Socket: AM5; Cœurs: 6 / 12 threads; Fréquence: 3,8 – 5,1 GHz; TDP: 65 W; Mémoire: DDR5", TypeComposant.Processeur, "AM5", "DDR5", conso: 88),
            P("processeurs", "Ryzen 7 7800X3D", "AMD", "CPU-AMD-7800X3D", 4590, 7, "Le processeur gaming de référence grâce à son cache 3D V-Cache de 96 Mo.", "Socket: AM5; Cœurs: 8 / 16 threads; Fréquence: 4,2 – 5,0 GHz; TDP: 120 W; Cache L3: 96 Mo", TypeComposant.Processeur, "AM5", "DDR5", conso: 120, vedette: true),
            P("processeurs", "Core i5-14600K", "Intel", "CPU-INT-14600K", 3390, 10, "14 cœurs hybrides (6P + 8E), débloqué pour l'overclocking.", "Socket: LGA1700; Cœurs: 14 / 20 threads; Fréquence: 3,5 – 5,3 GHz; TDP: 181 W; Mémoire: DDR4/DDR5", TypeComposant.Processeur, "LGA1700", null, conso: 181),
            P("processeurs", "Core i7-14700K", "Intel", "CPU-INT-14700K", 4790, 5, "20 cœurs pour le jeu, le streaming et la création de contenu.", "Socket: LGA1700; Cœurs: 20 / 28 threads; Fréquence: 3,4 – 5,6 GHz; TDP: 253 W; Mémoire: DDR4/DDR5", TypeComposant.Processeur, "LGA1700", null, conso: 253),
            P("processeurs", "Ryzen 5 5600", "AMD", "CPU-AMD-5600", 1190, 20, "Le choix économique sur plateforme AM4 avec mémoire DDR4.", "Socket: AM4; Cœurs: 6 / 12 threads; Fréquence: 3,5 – 4,4 GHz; TDP: 65 W; Mémoire: DDR4", TypeComposant.Processeur, "AM4", "DDR4", conso: 76),

            // Cartes mères
            P("cartes-meres", "MAG B650 Tomahawk WiFi", "MSI", "MB-MSI-B650T", 2490, 8, "Carte mère ATX AM5 complète : Wi-Fi 6E, 2,5 GbE, trois slots M.2.", "Socket: AM5; Chipset: B650; Format: ATX; Mémoire: DDR5 – 4 slots; M.2: 3", TypeComposant.CarteMere, "AM5", "DDR5", "ATX", conso: 25),
            P("cartes-meres", "ROG Strix B650E-I Gaming", "ASUS", "MB-ASU-B650I", 3290, 4, "Mini-ITX haut de gamme pour configurations compactes AM5.", "Socket: AM5; Chipset: B650E; Format: ITX; Mémoire: DDR5 – 2 slots; M.2: 2", TypeComposant.CarteMere, "AM5", "DDR5", "ITX", conso: 20),
            P("cartes-meres", "B760M DS3H DDR4", "Gigabyte", "MB-GIG-B760M", 1290, 11, "Micro-ATX économique pour Intel 12e à 14e génération avec DDR4.", "Socket: LGA1700; Chipset: B760; Format: mATX; Mémoire: DDR4 – 4 slots; M.2: 2", TypeComposant.CarteMere, "LGA1700", "DDR4", "mATX", conso: 20),
            P("cartes-meres", "TUF Gaming Z790-Plus WiFi", "ASUS", "MB-ASU-Z790", 2890, 6, "ATX Z790 robuste avec étage d'alimentation renforcé pour l'overclocking.", "Socket: LGA1700; Chipset: Z790; Format: ATX; Mémoire: DDR5 – 4 slots; M.2: 4", TypeComposant.CarteMere, "LGA1700", "DDR5", "ATX", conso: 30),
            P("cartes-meres", "B550-A PRO", "MSI", "MB-MSI-B550A", 1190, 9, "ATX AM4 fiable, PCIe 4.0 et double M.2.", "Socket: AM4; Chipset: B550; Format: ATX; Mémoire: DDR4 – 4 slots; M.2: 2", TypeComposant.CarteMere, "AM4", "DDR4", "ATX", conso: 20),

            // Mémoire
            P("memoire", "Vengeance DDR5 32 Go (2×16) 6000 MHz", "Corsair", "RAM-COR-D5-32", 1190, 25, "Kit DDR5 6000 CL30 optimisé AMD EXPO et Intel XMP 3.0.", "Type: DDR5; Capacité: 32 Go (2×16); Fréquence: 6000 MHz; Latence: CL30", TypeComposant.Memoire, mem: "DDR5", conso: 10),
            P("memoire", "Fury Beast DDR4 16 Go (2×8) 3200 MHz", "Kingston", "RAM-KIN-D4-16", 449, 30, "Kit DDR4 polyvalent pour plateformes AM4 et Intel DDR4.", "Type: DDR4; Capacité: 16 Go (2×8); Fréquence: 3200 MHz; Latence: CL16", TypeComposant.Memoire, mem: "DDR4", conso: 6),
            P("memoire", "Trident Z5 RGB DDR5 64 Go (2×32) 6400 MHz", "G.Skill", "RAM-GSK-D5-64", 2390, 6, "Kit haute capacité pour la création, la virtualisation et le développement.", "Type: DDR5; Capacité: 64 Go (2×32); Fréquence: 6400 MHz; Latence: CL32", TypeComposant.Memoire, mem: "DDR5", conso: 12),

            // Cartes graphiques
            P("cartes-graphiques", "GeForce RTX 4060 Ventus 2X 8 Go", "MSI", "GPU-MSI-4060", 3390, 14, "Le 1080p très haute qualité avec DLSS 3 et une faible consommation.", "GPU: RTX 4060; Mémoire: 8 Go GDDR6; Consommation: 115 W; Sorties: 3× DP, 1× HDMI", TypeComposant.CarteGraphique, conso: 115),
            P("cartes-graphiques", "GeForce RTX 4070 Super Dual 12 Go", "ASUS", "GPU-ASU-4070S", 6990, 6, "Le 1440p sans compromis, ray tracing et DLSS 3.", "GPU: RTX 4070 Super; Mémoire: 12 Go GDDR6X; Consommation: 220 W; Sorties: 3× DP, 1× HDMI", TypeComposant.CarteGraphique, conso: 220, vedette: true),
            P("cartes-graphiques", "Radeon RX 7800 XT Pulse 16 Go", "Sapphire", "GPU-SAP-7800XT", 5990, 5, "16 Go de VRAM pour le 1440p et les textures haute résolution.", "GPU: RX 7800 XT; Mémoire: 16 Go GDDR6; Consommation: 263 W; Sorties: 2× DP, 2× HDMI", TypeComposant.CarteGraphique, conso: 263),
            P("cartes-graphiques", "GeForce RTX 4090 Gaming OC 24 Go", "Gigabyte", "GPU-GIG-4090", 22990, 0, "Le sommet des performances 4K et IA. Actuellement en rupture.", "GPU: RTX 4090; Mémoire: 24 Go GDDR6X; Consommation: 450 W; Sorties: 3× DP, 1× HDMI", TypeComposant.CarteGraphique, conso: 450),

            // Stockage
            P("stockage", "990 PRO 1 To NVMe", "Samsung", "SSD-SAM-990-1T", 1290, 18, "SSD PCIe 4.0 jusqu'à 7 450 Mo/s pour le jeu et les gros projets.", "Interface: PCIe 4.0 NVMe; Capacité: 1 To; Lecture: 7450 Mo/s; Écriture: 6900 Mo/s", TypeComposant.Stockage, conso: 8),
            P("stockage", "WD_BLACK SN770 2 To", "Western Digital", "SSD-WD-SN770-2T", 1490, 12, "Grande capacité NVMe à prix contenu.", "Interface: PCIe 4.0 NVMe; Capacité: 2 To; Lecture: 5150 Mo/s; Écriture: 4850 Mo/s", TypeComposant.Stockage, conso: 6),
            P("stockage", "MX500 1 To SATA", "Crucial", "SSD-CRU-MX500-1T", 690, 22, "SSD SATA 2,5\" idéal pour moderniser un ancien PC.", "Interface: SATA III; Capacité: 1 To; Lecture: 560 Mo/s; Écriture: 510 Mo/s", TypeComposant.Stockage, conso: 4),

            // Alimentations
            P("alimentations", "RM650e 650 W 80+ Gold", "Corsair", "PSU-COR-RM650E", 990, 10, "Alimentation modulaire silencieuse, certifiée 80 PLUS Gold.", "Puissance: 650 W; Certification: 80+ Gold; Modulaire: Oui; Garantie: 7 ans", TypeComposant.Alimentation, puissance: 650),
            P("alimentations", "Pure Power 12 M 850 W", "be quiet!", "PSU-BQ-PP12M-850", 1390, 7, "850 W ATX 3.0 avec connecteur 12VHPWR pour cartes graphiques récentes.", "Puissance: 850 W; Certification: 80+ Gold; Modulaire: Oui; Norme: ATX 3.0", TypeComposant.Alimentation, puissance: 850),
            P("alimentations", "Focus GX-550 550 W", "Seasonic", "PSU-SEA-GX550", 890, 8, "Compacte et efficace pour les configurations bureautiques et 1080p.", "Puissance: 550 W; Certification: 80+ Gold; Modulaire: Oui; Garantie: 10 ans", TypeComposant.Alimentation, puissance: 550),

            // Boîtiers
            P("boitiers", "H5 Flow", "NZXT", "BOX-NZX-H5F", 990, 9, "Moyen tour au flux d'air optimisé, panneau verre trempé.", "Format: Moyen tour; Cartes mères: ATX, mATX, ITX; Ventilateurs: 2 inclus; Façade: Mesh", TypeComposant.Boitier, formats: "ATX,mATX,ITX"),
            P("boitiers", "MasterBox NR200P", "Cooler Master", "BOX-CM-NR200P", 1090, 5, "Le boîtier Mini-ITX de référence pour un PC compact et puissant.", "Format: SFF 18 L; Cartes mères: ITX; Ventilateurs: 2 inclus; GPU max: 330 mm", TypeComposant.Boitier, formats: "ITX"),
            P("boitiers", "Pop Mini Air", "Fractal Design", "BOX-FD-POPMINI", 890, 7, "Micro-ATX aéré et compact avec éclairage RGB.", "Format: Mini tour; Cartes mères: mATX, ITX; Ventilateurs: 3 inclus; Façade: Mesh", TypeComposant.Boitier, formats: "mATX,ITX"),

            // Écrans
            P("ecrans", "UltraGear 27GR83Q 27\" QHD 240 Hz", "LG", "ECR-LG-27GR83Q", 4290, 6, "Dalle QHD 240 Hz 1 ms pour le jeu compétitif.", "Taille: 27\"; Définition: 2560×1440; Fréquence: 240 Hz; Dalle: IPS; Temps de réponse: 1 ms", vedette: true),
            P("ecrans", "Odyssey G5 32\" QHD 165 Hz", "Samsung", "ECR-SAM-G5-32", 3190, 8, "Grand écran incurvé 1000R immersif.", "Taille: 32\"; Définition: 2560×1440; Fréquence: 165 Hz; Dalle: VA incurvée; Temps de réponse: 1 ms"),
            P("ecrans", "UltraSharp U2723QE 27\" 4K", "Dell", "ECR-DEL-U2723QE", 6490, 3, "Écran 4K IPS Black USB-C pour le développement et la photo.", "Taille: 27\"; Définition: 3840×2160; Fréquence: 60 Hz; Dalle: IPS Black; Connectique: USB-C 90 W"),

            // Périphériques
            P("peripheriques", "MX Master 3S", "Logitech", "PER-LOG-MX3S", 1090, 20, "Souris ergonomique silencieuse, molette MagSpeed et multi-appareils.", "Type: Souris sans fil; Capteur: 8000 DPI; Autonomie: 70 jours; Connexion: Bluetooth / Bolt"),
            P("peripheriques", "K8 Pro QMK", "Keychron", "PER-KEY-K8PRO", 1190, 2, "Clavier mécanique TKL remappable, hot-swap et sans fil.", "Type: Clavier mécanique TKL; Switchs: Gateron Brown; Connexion: Bluetooth / USB-C; Rétroéclairage: RGB"),
            P("peripheriques", "BlackShark V2 X", "Razer", "PER-RAZ-BSV2X", 590, 0, "Casque gaming léger avec isolation passive. En rupture.", "Type: Casque filaire; Haut-parleurs: 50 mm; Micro: Cardioïde; Poids: 240 g")
        );

        await db.SaveChangesAsync();
    }

    private static async Task AjouterCommandesDemoAsync(TechStoreDbContext db, string clientId)
    {
        var produits = await db.Produits.Where(p => p.Stock > 0).OrderBy(p => p.Id).Take(12).ToListAsync();
        var maintenant = DateTime.UtcNow;
        var modeles = new (int jours, StatutCommande statut, ModePaiement mode, int[] idx)[]
        {
            (21, StatutCommande.Livree, ModePaiement.Carte, new[] { 0 }),
            (12, StatutCommande.Livree, ModePaiement.ALaLivraison, new[] { 5, 15 }),
            (6, StatutCommande.Expediee, ModePaiement.Carte, new[] { 6, 10, 15 }),
            (2, StatutCommande.EnPreparation, ModePaiement.Carte, new[] { 2 }),
            (0, StatutCommande.Confirmee, ModePaiement.ALaLivraison, new[] { 8, 11 }),
        };

        var n = 1;
        foreach (var m in modeles)
        {
            var date = maintenant.AddDays(-m.jours);
            var cmd = new Commande
            {
                Numero = $"TS-{date:yyMMdd}-{n++:000}",
                UtilisateurId = clientId,
                Date = date,
                Statut = m.statut,
                NomLivraison = "Client Démo",
                AdresseLivraison = "Bd Moulay Youssef",
                VilleLivraison = "Casablanca",
                TelephoneLivraison = "0600000000",
            };
            foreach (var i in m.idx.Where(i => i < produits.Count))
            {
                var p = produits[i];
                cmd.Lignes.Add(new LigneCommande { ProduitId = p.Id, NomProduit = p.Nom, Quantite = 1, PrixUnitaire = p.Prix });
            }
            var sousTotal = cmd.Lignes.Sum(l => l.SousTotal);
            cmd.FraisLivraison = sousTotal >= 1000 ? 0 : 49;
            cmd.Total = sousTotal + cmd.FraisLivraison;
            var paye = m.mode == ModePaiement.Carte || m.statut == StatutCommande.Livree;
            cmd.Paiement = new Paiement
            {
                Mode = m.mode,
                Statut = paye ? StatutPaiement.Accepte : StatutPaiement.EnAttente,
                Reference = $"TEST-{Guid.NewGuid():N}"[..17].ToUpperInvariant(),
                Date = date
            };
            db.Commandes.Add(cmd);
        }
        await db.SaveChangesAsync();
    }
}
