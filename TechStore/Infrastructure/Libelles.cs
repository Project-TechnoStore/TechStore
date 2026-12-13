using TechStore.Models;

namespace TechStore;

/// <summary>Méthodes d'extension (rappel C#) : libellés français et classes CSS des énumérations.</summary>
public static class Libelles
{
    public static string Libelle(this StatutCommande s) => s switch
    {
        StatutCommande.Confirmee => "Confirmée",
        StatutCommande.EnPreparation => "En préparation",
        StatutCommande.Expediee => "Expédiée",
        StatutCommande.Livree => "Livrée",
        StatutCommande.Annulee => "Annulée",
        StatutCommande.AttentePaiement => "Paiement en attente",
        _ => s.ToString()
    };

    public static string Ton(this StatutCommande s) => s switch
    {
        StatutCommande.Livree => "ok",
        StatutCommande.Annulee => "danger",
        StatutCommande.Expediee => "info",
        StatutCommande.AttentePaiement => "warn",
        _ => "warn"
    };

    public static string Icone(this StatutCommande s) => s switch
    {
        StatutCommande.Confirmee => "circle-check",
        StatutCommande.EnPreparation => "package",
        StatutCommande.Expediee => "truck",
        StatutCommande.Livree => "house",
        StatutCommande.Annulee => "circle-x",
        StatutCommande.AttentePaiement => "credit-card",
        _ => "circle"
    };

    public static string Libelle(this ModePaiement m) => m switch
    {
        ModePaiement.ALaLivraison => "Paiement à la livraison",
        ModePaiement.Carte => "Carte bancaire",
        _ => m.ToString()
    };

    public static string Libelle(this TypeTransaction t) => t switch
    {
        TypeTransaction.SessionCreee => "Page de paiement ouverte",
        TypeTransaction.PaiementReussi => "Paiement réussi",
        TypeTransaction.PaiementEchoue => "Paiement échoué",
        TypeTransaction.SessionExpiree => "Paiement expiré",
        TypeTransaction.Remboursement => "Remboursement",
        _ => t.ToString()
    };

    public static string Libelle(this StatutPaiement s) => s switch
    {
        StatutPaiement.EnAttente => "En attente",
        StatutPaiement.Accepte => "Accepté",
        StatutPaiement.Refuse => "Refusé",
        StatutPaiement.Rembourse => "Remboursé",
        _ => s.ToString()
    };

    public static string Libelle(this SujetContact s) => s switch
    {
        SujetContact.Commande => "Question sur une commande",
        SujetContact.Retour => "Retour ou annulation",
        SujetContact.Produit => "Question sur un produit",
        SujetContact.Donnees => "Données personnelles",
        _ => "Autre demande"
    };

    public static string Libelle(this StatutMessage s) => s switch
    {
        StatutMessage.Nouveau => "Nouveau",
        StatutMessage.EnCours => "En cours",
        _ => "Traité"
    };

    public static string Libelle(this MotifStock m) => m switch
    {
        MotifStock.Vente => "Vente",
        MotifStock.Annulation => "Annulation",
        MotifStock.Correction => "Correction",
        MotifStock.Reception => "Réception",
        MotifStock.Import => "Import",
        _ => m.ToString()
    };

    public static string Libelle(this TypeComposant t) => t switch
    {
        TypeComposant.Processeur => "Processeur",
        TypeComposant.CarteMere => "Carte mère",
        TypeComposant.Memoire => "Mémoire RAM",
        TypeComposant.CarteGraphique => "Carte graphique",
        TypeComposant.Stockage => "Stockage",
        TypeComposant.Alimentation => "Alimentation",
        TypeComposant.Boitier => "Boîtier",
        _ => "—"
    };

    public static string Icone(this TypeComposant t) => t switch
    {
        TypeComposant.Processeur => "cpu",
        TypeComposant.CarteMere => "circuit-board",
        TypeComposant.Memoire => "memory-stick",
        TypeComposant.CarteGraphique => "gauge",
        TypeComposant.Stockage => "hard-drive",
        TypeComposant.Alimentation => "plug-zap",
        TypeComposant.Boitier => "box",
        _ => "package"
    };

    private static readonly System.Globalization.NumberFormatInfo Fr = new()
    {
        NumberGroupSeparator = " ", NumberDecimalSeparator = ",", NumberGroupSizes = new[] { 3 }
    };

    /// <summary>Format monétaire MAD : « 12 990 MAD ».</summary>
    public static string Mad(this decimal montant) =>
        montant.ToString(montant % 1 == 0 ? "#,0" : "#,0.00", Fr) + " MAD";
}
