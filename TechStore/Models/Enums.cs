namespace TechStore.Models;

/// <summary>RG06 — cycle de vie d'une commande.</summary>
public enum StatutCommande
{
    Confirmee = 0,
    EnPreparation = 1,
    Expediee = 2,
    Livree = 3,
    Annulee = 4,
    /// <summary>Carte bancaire : commande créée, stock réservé, en attente de la confirmation de Stripe.</summary>
    AttentePaiement = 5
}

public enum ModePaiement
{
    ALaLivraison = 0,
    Carte = 1
}

/// <summary>4.1 — le paiement à la livraison est « En attente » ; en mode test il est accepté ou refusé.</summary>
/// <summary>Événements enregistrés dans l'historique des transactions.</summary>
public enum TypeTransaction
{
    SessionCreee = 0,
    PaiementReussi = 1,
    PaiementEchoue = 2,
    SessionExpiree = 3,
    Remboursement = 4
}

public enum StatutPaiement
{
    EnAttente = 0,
    Accepte = 1,
    Refuse = 2,
    Rembourse = 3
}

/// <summary>Type de composant utilisé par le configurateur PC (RG08).</summary>
public enum TypeComposant
{
    Aucun = 0,
    Processeur = 1,
    CarteMere = 2,
    Memoire = 3,
    CarteGraphique = 4,
    Stockage = 5,
    Alimentation = 6,
    Boitier = 7
}

public static class Roles
{
    public const string Administrateur = "Administrateur";
    public const string Client = "Client";
}
