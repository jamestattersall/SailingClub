namespace SailingClub.Domain;

/// <summary>
/// Where a top-level menu sits: along the top or down the left of the public site, or in the club office side panel.
/// Sub-items follow their top-level menu.
/// </summary>
public enum MenuPlacement : byte { Top = 1, Left = 2, Office = 3 }

/// <summary>What clicking a menu item does.</summary>
public enum MenuItemKind : byte
{
    /// <summary>Nothing: it only opens its sub-menu.</summary>
    None = 1,
    /// <summary>Shows the item's own text as a page on the home page.</summary>
    Page = 2,
    /// <summary>Goes to a web address (another site, or a page of this app such as #/signup).</summary>
    Url = 3,
    /// <summary>Opens a document uploaded by an admin.</summary>
    Document = 4,
    /// <summary>Shows an article written on the Articles screen (sections with sub-titles and pictures).</summary>
    Article = 5
}

/// <summary>How an article's sections are shown.</summary>
public enum ArticleLayout : byte
{
    /// <summary>Every section shown in full.</summary>
    Expanded = 1,
    /// <summary>Only the sub-titles; clicking one opens its text and picture, like an FAQ.</summary>
    Collapsed = 2
}

/// <summary>
/// A document written in the app (not an uploaded file): an optional title and sections in order. A menu item shows it.
/// </summary>
public class Article
{
    public int ArticleId { get; set; }
    /// <summary>Optional. Without one the page is headed by the menu item's name.</summary>
    public string Title { get; set; } = "";
    public ArticleLayout Layout { get; set; } = ArticleLayout.Expanded;
    public DateTime UpdatedAt { get; set; } // UTC
    public List<ArticleSection> Sections { get; set; } = [];
}

/// <summary>
/// One section of an article: a sub-title, text in the site's simple formatting (never HTML) and an optional picture.
/// The picture's bytes live in <see cref="ArticleSectionPicture"/>; a new picture gets a new PublicId, so its link can be
/// cached for good.
/// </summary>
public class ArticleSection
{
    public int ArticleSectionId { get; set; }
    public int ArticleId { get; set; }
    public Article Article { get; set; } = null!;
    /// <summary>Order in the article, lowest first.</summary>
    public int SortOrder { get; set; }
    public string Subtitle { get; set; } = "";
    public string Body { get; set; } = "";
    /// <summary>What the picture shows, read out by screen readers.</summary>
    public string PictureDescription { get; set; } = "";
    public Guid? PicturePublicId { get; set; }
    public string? PictureFileName { get; set; }
    public string? PictureContentType { get; set; }
    public long PictureSize { get; set; }
    public ArticleSectionPicture? Picture { get; set; }
}

public class ArticleSectionPicture
{
    public int ArticleSectionId { get; set; }
    public byte[] Data { get; set; } = [];
}

/// <summary>A public-site menu item. Items with no parent are the top-level menus; any item can have sub-items.</summary>
public class SiteMenuItem
{
    public int SiteMenuItemId { get; set; }
    public int? ParentId { get; set; }
    public SiteMenuItem? Parent { get; set; }
    public List<SiteMenuItem> Children { get; set; } = [];
    public string Label { get; set; } = "";
    /// <summary>Order among siblings, lowest first.</summary>
    public int SortOrder { get; set; }
    /// <summary>Only used on top-level items.</summary>
    public MenuPlacement Placement { get; set; } = MenuPlacement.Top;
    public bool IsVisible { get; set; } = true;
    /// <summary>Shown (with everything under it) only to current members and club staff. Its pages and documents are refused to anyone else.</summary>
    public bool MembersOnly { get; set; }
    public MenuItemKind Kind { get; set; } = MenuItemKind.None;
    public string? Url { get; set; }
    public int? SiteDocumentId { get; set; }
    public SiteDocument? Document { get; set; }
    public int? ArticleId { get; set; }
    public Article? Article { get; set; }
    /// <summary>The page text (Kind = Page), in the site's simple formatting (headings, lists, bold, links). Never HTML.</summary>
    public string? Content { get; set; }
    /// <summary>At most one item: its page text is shown on the home page itself.</summary>
    public bool ShowOnHomePage { get; set; }
}

/// <summary>A file an admin uploaded for the public site. The bytes live in <see cref="SiteDocumentFile"/> so lists stay light.</summary>
public class SiteDocument
{
    public int SiteDocumentId { get; set; }
    /// <summary>Used in the public link instead of the ID, so documents cannot be found by counting.</summary>
    public Guid PublicId { get; set; }
    public string Title { get; set; } = "";
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long Size { get; set; }
    public DateTime UploadedAt { get; set; } // UTC
    public SiteDocumentFile File { get; set; } = null!;
}

public class SiteDocumentFile
{
    public int SiteDocumentId { get; set; }
    public byte[] Data { get; set; } = [];
}

/// <summary>
/// A picture in the home page carousel, uploaded by an admin. The bytes live in <see cref="CarouselImageFile"/> so lists
/// stay light. A picture is never changed after upload (only its description, order and visibility), so its link can be
/// cached for good.
/// </summary>
public class CarouselImage
{
    public int CarouselImageId { get; set; }
    /// <summary>Used in the public link instead of the ID.</summary>
    public Guid PublicId { get; set; }
    /// <summary>What the picture shows, read out by screen readers.</summary>
    public string Description { get; set; } = "";
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long Size { get; set; }
    /// <summary>Order in the carousel, lowest first.</summary>
    public int SortOrder { get; set; }
    public bool IsVisible { get; set; } = true;
    public DateTime UploadedAt { get; set; } // UTC
    public CarouselImageFile File { get; set; } = null!;
}

public class CarouselImageFile
{
    public int CarouselImageId { get; set; }
    public byte[] Data { get; set; } = [];
}

/// <summary>
/// The membership information page (#/signup), shown before the join form. One row, edited by admins on the Membership
/// information screen: a picture and a paragraph of text. The membership types and boat fees on the page come from their
/// own tables. The picture's bytes live in <see cref="JoinPagePicture"/>; a new picture gets a new PublicId, so its link
/// can be cached for good.
/// </summary>
public class JoinPageContent
{
    public int JoinPageContentId { get; set; }
    /// <summary>Formatted like the website pages (blank line between paragraphs, **bold**, [links](https://...)).</summary>
    public string Text { get; set; } = "";
    /// <summary>What the picture shows, read out by screen readers.</summary>
    public string PictureDescription { get; set; } = "";
    public Guid? PicturePublicId { get; set; }
    public string? PictureFileName { get; set; }
    public string? PictureContentType { get; set; }
    public long PictureSize { get; set; }
    public DateTime UpdatedAt { get; set; } // UTC
    public JoinPagePicture? Picture { get; set; }
}

public class JoinPagePicture
{
    public int JoinPageContentId { get; set; }
    public byte[] Data { get; set; } = [];
}
