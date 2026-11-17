using System.Security.Cryptography;

namespace HomeImprovements.Web.Security;

/// <summary>Basic response headers that harden the browser side. The CSP is written for Blazor Server and MudBlazor.</summary>
public static class SecurityHeaders
{
    /// <summary><see cref="HttpContext.Items"/> key of the per-request nonce that allows the page's own inline import map.</summary>
    public const string NonceKey = "csp-nonce";

    // MudBlazor sets inline styles, so style-src needs 'unsafe-inline'. Scripts come only from this site
    // (plus the nonce for the import map). Google Fonts serve Roboto. ws:/wss: is the Blazor circuit connection.
    internal static string BuildContentSecurityPolicy(string nonce) =>
        $"default-src 'self'; " +
        $"script-src 'self' 'nonce-{nonce}'; " +
        "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; " +
        "font-src 'self' https://fonts.gstatic.com data:; " +
        "img-src 'self' data:; " +
        "connect-src 'self' ws: wss:; " +
        "manifest-src 'self'; " +
        "object-src 'none'; " +
        "base-uri 'self'; " +
        "form-action 'self'; " +
        "frame-ancestors 'none'";

    public static IApplicationBuilder UseHomeImprovementsSecurityHeaders(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
            context.Items[NonceKey] = nonce;

            context.Response.OnStarting(() =>
            {
                var headers = context.Response.Headers;
                headers["X-Content-Type-Options"] = "nosniff";
                headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
                headers["X-Frame-Options"] = "DENY";
                headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
                headers["Content-Security-Policy"] = BuildContentSecurityPolicy(nonce);
                return Task.CompletedTask;
            });

            await next();
        });
}
