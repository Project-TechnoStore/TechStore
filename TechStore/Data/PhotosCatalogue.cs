namespace TechStore.Data;

/// <summary>
/// Photo Wikimedia Commons retenue pour chaque produit du catalogue initial (référence → titre du fichier).
/// Choix vérifiés visuellement ; quand le modèle exact n'existe pas sur Commons, la photo montre
/// un modèle proche de la même marque ou de la même gamme.
/// </summary>
public static class PhotosCatalogue
{
    public static readonly IReadOnlyDictionary<string, string> Fichiers = new Dictionary<string, string>
    {
        ["PC-ASU-G14"] = "File:ASUS ROG Zephyrus 2026-08-15 G14.jpg",
        ["PC-LEN-T14"] = "File:ThinkPad T14.jpg",
        ["PC-APL-AIR13"] = "File:M2 Macbook Air Midnight model - 1.jpg",
        ["PC-DEL-XPS13"] = "File:Dell XPS 13 (2018).png",
        ["PC-HP-VIC15"] = "File:HP Victus 15 gaming laptop side view.jpg",
        ["CPU-AMD-7600"] = "File:AMD Ryzen 5 7600 top IMGP6773 smial wp.jpg",
        ["CPU-AMD-7800X3D"] = "File:AMD@5nmCCD(6nmIOD)@Zen4@Raphael@Ryzen 7 7800X3D@100-000000910 BS 2312PGY 9LW3390030138 DSCx01.jpg",
        ["CPU-INT-14600K"] = "File:Intel Core i5 13600K.jpg",
        ["CPU-INT-14700K"] = "File:Intel Core i7 13700K.jpg",
        ["CPU-AMD-5600"] = "File:AMD Ryzen 5 2600 (39851733273).jpg",
        ["MB-MSI-B650T"] = "File:MSI B550 Tomahawk 19354.jpg",
        ["MB-ASU-B650I"] = "File:ASUS ROG STRIX Z890-I GAMING WIFI.png",
        ["MB-GIG-B760M"] = "File:Gigabyte GA-H87M-D3H motherboard µATX with Intel Socket 1150.jpg",
        ["MB-ASU-Z790"] = "File:ASUS TUF B450-PLUS GAMING 20181221.jpg",
        ["MB-MSI-B550A"] = "File:MSI X470 Gaming Plus Max 18509.jpg",
        ["RAM-COR-D5-32"] = "File:2023 Pamięci Corsair Vengeance RGB.jpg",
        ["RAM-KIN-D4-16"] = "File:HyperX Fury 4gb DDR3.jpg",
        ["RAM-GSK-D5-64"] = "File:Tridentz red RAM.JPG",
        ["GPU-MSI-4060"] = "File:MSI GeForce RTX 3050 Ventus 2X E 6G OC - front view.jpg",
        ["GPU-ASU-4070S"] = "File:ASUS Dual GeForce GTX 1060 3GB OC Edition - three-quarter view.jpg",
        ["GPU-SAP-7800XT"] = "File:Sapphire AMD Radeon RX 7900 XTX.jpg",
        ["GPU-GIG-4090"] = "File:Asus Strix RTX 4090.jpg",
        ["SSD-SAM-990-1T"] = "File:SAMSUNG M.2 NVMe SSD 990 PRO 4TB.jpg",
        ["SSD-WD-SN770-2T"] = "File:Western Digital SN850X NVME solid state drive 8TB front side.jpg",
        ["SSD-CRU-MX500-1T"] = "File:CT1000MX500SSD1 rear 20210220.jpg",
        ["PSU-COR-RM650E"] = "File:Corsair CX600M 1 2019-05-06.jpg",
        ["PSU-BQ-PP12M-850"] = "File:Be quiet! Straight Power 12 1200W 20240405 HOF1624-HDR RAW-Export 000101.png",
        ["PSU-SEA-GX550"] = "File:Seasonic PSU boxes at WirForce Shop 20221105.jpg",
        ["BOX-NZX-H5F"] = "File:NZXT H500i case empty 10-13-2018.jpg",
        ["BOX-CM-NR200P"] = "File:Cooler Master Elite Midnight Black Mini-ITX Case 1 2019-02-16.jpg",
        ["BOX-FD-POPMINI"] = "File:Fractal Design Focus G.jpg",
        ["ECR-LG-27GR83Q"] = "File:LG UltraFine 5K Display.jpg",
        ["ECR-SAM-G5-32"] = "File:Samsung Monitor 1 2018-11-19.jpg",
        ["ECR-DEL-U2723QE"] = "File:Dell Computer Monitor.png",
        ["PER-LOG-MX3S"] = "File:Logitech MX Master 3S HS10.jpg",
        ["PER-KEY-K8PRO"] = "File:Keychron K8 Non-Backlight Wireless Mechanical Keyboard.jpg",
        ["PER-RAZ-BSV2X"] = "File:Razer Dadeland Mall, Miami Florida, February 2023 - Headphones.jpg",
    };
}
