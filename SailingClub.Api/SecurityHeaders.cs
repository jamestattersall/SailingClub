using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
namespace SailingClub.Api;

/// <summary>
/// Security headers on every response, and a Content-Security-Policy on the page itself (index.html).
/// The policy lets the page load scripts, styles, pictures and data only from this site, so injected markup cannot pull in
/// or run script from elsewhere, and stops other sites framing the app. Two allowances the app needs:
/// - 'unsafe-eval': Vue compiles the templates in index.html in the browser, which uses new Function.
/// - the inline import map, allowed by its SHA-256 hash, worked out from index.html when the app starts (edit it freely,
///   then restart). Any other inline script is refused, so scripts go in their own files.
/// In Development only, connections to localhost are allowed too, for Visual Studio's Browser Link and hot reload.
/// Inline styles are allowed: the templates use a few style attributes, and styles cannot run script.
/// </summary>
public static partial class SecurityHeaders
{
    public static void UseSecurityHeaders(this WebApplication app)
    {
        var csp = BuildPolicy(app.Environment.WebRootPath, app.Environment.IsDevelopment());
        app.Use((ctx, next) =>
        {
            ctx.Response.OnStarting(() =>
            {
                var h = ctx.Response.Headers;
                h.XContentTypeOptions = "nosniff";
                h.XFrameOptions = "DENY";
                h["Referrer-Policy"] = "strict-origin-when-cross-origin";
                h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
                // Only on the page: a policy on a PDF or picture opened in its own tab could stop the browser showing it.
                if (ctx.Response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) == true)
                    h.ContentSecurityPolicy = csp;
                return Task.CompletedTask;
            });
            return next(ctx);
        });
    }

    private static string BuildPolicy(string webRoot, bool development)
    {
        // In Development, Visual Studio's Browser Link and hot reload talk to their own servers on localhost (any port).
        var devTools = development ? " http://localhost:* ws://localhost:* wss://localhost:*" : "";
        // The browser reads CRLF as LF before hashing, so do the same (the file may have either, depending on the checkout).
        var html = File.ReadAllText(Path.Combine(webRoot, "index.html")).Replace("\r\n", "\n").Replace('\r', '\n');
        var hashes = ImportMap().Matches(html)
            .Select(m => $" 'sha256-{Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(m.Groups[1].Value)))}'");
        return "default-src 'self'; " +
               $"script-src 'self' 'unsafe-eval'{string.Concat(hashes)}; " +
               "style-src 'self' 'unsafe-inline'; " +
               "img-src 'self' data: blob:; " +
               $"connect-src 'self'{devTools}; " +
               "object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";
    }

    // The text between the tags is what the browser hashes, exactly as written (spaces and line breaks included).
    [GeneratedRegex(@"<script type=""importmap"">(.*?)</script>", RegexOptions.Singleline)]
    private static partial Regex ImportMap();
}
