using System.Text.RegularExpressions;
using SailingClub.Domain;
namespace SailingClub.Api;

/// <summary>Rules for the admin-edited public menus and documents.</summary>
public static partial class SiteContentRules
{
    public const int MaxTopMenus = 4;
    /// <summary>Top-level menu plus three levels of sub-menu. Deeper than that is hard to use on a phone.</summary>
    public const int MaxDepth = 4;
    public const long MaxDocumentBytes = 20 * 1024 * 1024;

    /// <summary>
    /// Allowed document types, by extension. The content type sent to browsers comes from this list, never from the upload,
    /// and HTML, SVG and scripts are deliberately absent: served from this site they could run script as the site.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> DocumentTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = "application/pdf",
        [".doc"] = "application/msword",
        [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        [".xls"] = "application/vnd.ms-excel",
        [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        [".ppt"] = "application/vnd.ms-powerpoint",
        [".pptx"] = "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        [".odt"] = "application/vnd.oasis.opendocument.text",
        [".ods"] = "application/vnd.oasis.opendocument.spreadsheet",
        [".txt"] = "text/plain",
        [".csv"] = "text/csv",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".gif"] = "image/gif"
    };

    /// <summary>Types the browser can show in a tab. Everything else is downloaded.</summary>
    public static bool OpensInBrowser(string contentType) =>
        contentType is "application/pdf" or "text/plain" || contentType.StartsWith("image/");

    /// <summary>
    /// A link an admin may put in a menu: a web or email address, or a path on this site (#/signup, /api/site/documents/...).
    /// Anything else (javascript:, data: and the like) is refused.
    /// </summary>
    public static bool IsAllowedUrl(string url) =>
        // "//x" and "/\x" are other sites to a browser, not paths on this one.
        url.StartsWith("#/") || (url.StartsWith('/') && url.Length > 1 && url[1] is not ('/' or '\\')) || url == "/" ||
        (Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" or "mailto" or "tel");

    public static string DocumentUrl(SiteDocument d) => $"/api/site/documents/{d.PublicId:N}/{SafeFileName(d.FileName)}";

    // ---- Home page carousel pictures
    public const long MaxPictureBytes = 8 * 1024 * 1024;

    /// <summary>Picture types for the carousel, by extension. As with documents, the content type comes from here, never the upload.</summary>
    public static readonly IReadOnlyDictionary<string, string> PictureTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp"
    };

    /// <summary>True when the file's first bytes match its type, so a renamed file of another kind is refused.</summary>
    public static bool LooksLikePicture(ReadOnlySpan<byte> data, string contentType) => contentType switch
    {
        "image/jpeg" => data.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]),
        "image/png" => data.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]),
        "image/webp" => data.Length >= 12 && data[..4].SequenceEqual("RIFF"u8) && data[8..12].SequenceEqual("WEBP"u8),
        _ => false
    };

    public static string PictureUrl(CarouselImage c) => $"/api/site/pictures/{c.PublicId:N}/{SafeFileName(c.FileName)}";

    /// <summary>The membership information page's picture, or null when it has none.</summary>
    public static string? JoinPictureUrl(Guid? publicId, string? fileName) =>
        publicId is { } id ? $"/api/site/join-picture/{id:N}/{SafeFileName(fileName ?? "picture")}" : null;

    /// <summary>The file name for the link: letters, digits, dot, dash and underscore only.</summary>
    public static string SafeFileName(string name)
    {
        var cleaned = UnsafeChars().Replace(Path.GetFileName(name), "-").Trim('-');
        return cleaned.Length == 0 ? "document" : cleaned;
    }

    [GeneratedRegex(@"[^A-Za-z0-9._-]+")]
    private static partial Regex UnsafeChars();

    /// <summary>
    /// Builds the visible menu tree from every item. A hidden item hides everything under it, and so does a members-only
    /// item unless <paramref name="membersView"/> (the viewer is a current member or staff).
    /// Items must have their Document loaded when they link to one.
    /// </summary>
    public static List<SiteMenuNode> BuildTree(IReadOnlyCollection<SiteMenuItem> all, MenuPlacement placement, bool membersView)
    {
        var byParent = all.Where(i => i.IsVisible && (membersView || !i.MembersOnly)).ToLookup(i => i.ParentId);
        List<SiteMenuNode> Nodes(int? parentId, int depth) => depth > MaxDepth ? [] : byParent[parentId]
            .Where(i => parentId is not null || i.Placement == placement)
            .OrderBy(i => i.SortOrder).ThenBy(i => i.SiteMenuItemId)
            .Select(i => ToNode(i, Nodes(i.SiteMenuItemId, depth + 1)))
            .ToList();
        return Nodes(null, 1);
    }

    /// <summary>True when the item, or any menu above it, is members-only.</summary>
    public static bool IsMembersOnly(IReadOnlyDictionary<int, SiteMenuItem> byId, int id)
    {
        int? cur = id;
        for (var depth = 0; cur is int c && depth <= MaxDepth && byId.TryGetValue(c, out var item); depth++)
        {
            if (item.MembersOnly) return true;
            cur = item.ParentId;
        }
        return false;
    }

    private static SiteMenuNode ToNode(SiteMenuItem i, List<SiteMenuNode> children)
    {
        var href = i.Kind switch
        {
            MenuItemKind.Page => $"#/page/{i.SiteMenuItemId}",
            MenuItemKind.Url => i.Url,
            MenuItemKind.Document when i.Document is not null => DocumentUrl(i.Document),
            _ => null
        };
        // Other sites and documents open in a new tab; pages of this app and mailto/tel links do not.
        var external = i.Kind == MenuItemKind.Document ||
                       (href is not null && (href.StartsWith("http://") || href.StartsWith("https://")));
        return new SiteMenuNode(i.SiteMenuItemId, i.Label, href, external, children);
    }
}
