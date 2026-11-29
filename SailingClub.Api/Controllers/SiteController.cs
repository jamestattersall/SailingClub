using System.Net.Mime;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

/// <summary>The public site's menus, pages and documents, as edited on the Website menus screen. Anyone may read these.</summary>
[ApiController, Route("api/site"), AllowAnonymous]
public class SiteController(ClubDbContext db) : ControllerBase
{
    /// <summary>Both menus and the home page text, in one call when the app starts.</summary>
    [HttpGet]
    public async Task<SiteDto> Get()
    {
        var all = await db.SiteMenuItems.AsNoTracking().Include(i => i.Document).ToListAsync();
        // The home page text shows even if its item is hidden from the menus.
        var home = all.FirstOrDefault(i => i.ShowOnHomePage && i.Kind == MenuItemKind.Page);
        var pictures = await db.CarouselImages.AsNoTracking().Where(c => c.IsVisible)
            .OrderBy(c => c.SortOrder).ThenBy(c => c.CarouselImageId).ToListAsync();
        return new SiteDto(
            SiteContentRules.BuildTree(all, MenuPlacement.Top),
            SiteContentRules.BuildTree(all, MenuPlacement.Left),
            home is null ? null : new SitePageDto(home.SiteMenuItemId, home.Label, home.Content ?? ""),
            pictures.Select(c => new CarouselPictureDto(SiteContentRules.PictureUrl(c), c.Description)).ToList());
    }

    /// <summary>
    /// A home page carousel picture. A picture's bytes never change (a new upload gets a new link), so browsers may keep it
    /// for good instead of downloading it on every visit.
    /// </summary>
    [HttpGet("pictures/{publicId:guid}/{name?}")]
    public async Task<IActionResult> Picture(Guid publicId, string? name)
    {
        var c = await db.CarouselImages.AsNoTracking().Include(x => x.File).FirstOrDefaultAsync(x => x.PublicId == publicId);
        if (c is null) return NotFound();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        return File(c.File.Data, c.ContentType);
    }

    /// <summary>The Club Office's picture and text for the membership information page. (Types and fees come from /api/signup/options.)</summary>
    [HttpGet("join")]
    public async Task<JoinPageDto> Join()
    {
        var p = await db.JoinPages.AsNoTracking()
            .Select(x => new { x.Text, x.PictureDescription, x.PicturePublicId, x.PictureFileName }).FirstOrDefaultAsync();
        return p is null ? new JoinPageDto("", null, "")
            : new JoinPageDto(p.Text, SiteContentRules.JoinPictureUrl(p.PicturePublicId, p.PictureFileName), p.PictureDescription);
    }

    /// <summary>The membership information page's picture. A new picture gets a new link, so browsers may keep this one for good.</summary>
    [HttpGet("join-picture/{publicId:guid}/{name?}")]
    public async Task<IActionResult> JoinPicture(Guid publicId, string? name)
    {
        var p = await db.JoinPages.AsNoTracking().Where(x => x.PicturePublicId == publicId)
            .Select(x => new { x.PictureContentType, x.Picture!.Data }).FirstOrDefaultAsync();
        if (p is null) return NotFound();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        return File(p.Data, p.PictureContentType ?? "application/octet-stream");
    }

    /// <summary>A menu item's page of text. Only items visible in the menus (and the home page item) can be opened.</summary>
    [HttpGet("pages/{id:int}")]
    public async Task<ActionResult<SitePageDto>> Page(int id)
    {
        var item = await db.SiteMenuItems.AsNoTracking().FirstOrDefaultAsync(i => i.SiteMenuItemId == id);
        if (item is null || item.Kind != MenuItemKind.Page) return NotFound();

        if (!item.ShowOnHomePage)
        {
            // Visible only if it and every menu above it are visible.
            var visibility = await db.SiteMenuItems.AsNoTracking()
                .ToDictionaryAsync(i => i.SiteMenuItemId, i => (i.ParentId, i.IsVisible));
            int? cur = id;
            for (var depth = 0; cur is int c; depth++)
            {
                if (depth >= SiteContentRules.MaxDepth || !visibility.TryGetValue(c, out var v) || !v.IsVisible) return NotFound();
                cur = v.ParentId;
            }
        }

        return new SitePageDto(item.SiteMenuItemId, item.Label, item.Content ?? "");
    }

    /// <summary>An uploaded document. The name in the link is for people; the ID is what counts.</summary>
    [HttpGet("documents/{publicId:guid}/{name?}")]
    public async Task<IActionResult> Document(Guid publicId, string? name)
    {
        var d = await db.SiteDocuments.AsNoTracking().Include(x => x.File).FirstOrDefaultAsync(x => x.PublicId == publicId);
        if (d is null) return NotFound();

        Response.Headers.XContentTypeOptions = "nosniff";
        var disposition = new ContentDisposition
        {
            FileName = SiteContentRules.SafeFileName(d.FileName),
            Inline = SiteContentRules.OpensInBrowser(d.ContentType)
        };
        Response.Headers.ContentDisposition = disposition.ToString();
        return File(d.File.Data, d.ContentType);
    }
}
