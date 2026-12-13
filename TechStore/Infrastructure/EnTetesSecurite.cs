namespace TechStore.Infrastructure;

/// <summary>Accès au nonce CSP de la requête courante, à placer sur les balises &lt;script&gt; en ligne.</summary>
public static class EnTetesSecurite
{
    public const string CleNonce = "csp-nonce";

    public static string Nonce(this HttpContext ctx) => ctx.Items[CleNonce] as string ?? "";
}
