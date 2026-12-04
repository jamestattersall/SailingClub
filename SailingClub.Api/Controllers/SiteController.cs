using System.Net.Mime;
using System.Security.Claims;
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
        var membersView = await MembersViewAsync();
        // The home page text shows even if its item is hidden from the menus, but members-only text only to members.
        var home = all.FirstOrDefault(i => i.ShowOnHomePage && i.Kind == MenuItemKind.Page);
        if (home is not null && !membersView && SiteContentRules.IsMembersOnly(all.ToDictionary(i => i.SiteMenuItemId), home.SiteMenuItemId))
            home = null;
        var pictures = await db.CarouselImages.AsNoTracking().Where(c => c.IsVisible)
            .OrderBy(c => c.SortOrder).ThenBy(c => c.CarouselImageId).ToListAsync();
        return new SiteDto(
            SiteContentRules.BuildTree(all, MenuPlacement.Top, membersView),
            SiteContentRules.BuildTree(all, MenuPlacement.Left, membersView),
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
        var all = await db.SiteMenuItems.AsNoTracking().ToDictionaryAsync(i => i.SiteMenuItemId);
        if (!all.TryGetValue(id, out var item) || item.Kind != MenuItemKind.Page) return NotFound();

        if (!item.ShowOnHomePage)
        {
            // Visible only if it and every menu above it are visible.
            int? cur = id;
            for (var depth = 0; cur is int c; depth++)
            {
                if (depth >= SiteContentRules.MaxDepth || !all.TryGetValue(c, out var v) || !v.IsVisible) return NotFound();
                cur = v.ParentId;
            }
        }
        if (SiteContentRules.IsMembersOnly(all, id) && !await MembersViewAsync())
            return Problem("This page is for club members. Sign in to read it.", statusCode: 403);

        return new SitePageDto(item.SiteMenuItemId, item.Label, item.Content ?? "");
    }

    /// <summary>An uploaded document. The name in the link is for people; the ID is what counts.</summary>
    [HttpGet("documents/{publicId:guid}/{name?}")]
    public async Task<IActionResult> Document(Guid publicId, string? name)
    {
        var d = await db.SiteDocuments.AsNoTracking().Include(x => x.File).FirstOrDefaultAsync(x => x.PublicId == publicId);
        if (d is null) return NotFound();

        // A document that only members-only menus link to is for members only. One no menu links to stays open to anyone with the link.
        var all = await db.SiteMenuItems.AsNoTracking().ToDictionaryAsync(i => i.SiteMenuItemId);
        var usedBy = all.Values.Where(i => i.Kind == MenuItemKind.Document && i.SiteDocumentId == d.SiteDocumentId).ToList();
        if (usedBy.Count > 0 && usedBy.All(i => SiteContentRules.IsMembersOnly(all, i.SiteMenuItemId)) && !await MembersViewAsync())
            return Problem("This document is for club members. Sign in to open it.", statusCode: 403);

        Response.Headers.XContentTypeOptions = "nosniff";
        var disposition = new ContentDisposition
        {
            FileName = SiteContentRules.SafeFileName(d.FileName),
            Inline = SiteContentRules.OpensInBrowser(d.ContentType)
        };
        Response.Headers.ContentDisposition = disposition.ToString();
        return File(d.File.Data, d.ContentType);
    }

    /// <summary>
    /// True when the viewer may see members-only menus: club staff, or a member with a paid membership for this season or a
    /// later one (the welcome's "Active"). Never by acting for a member: the header only counts on /api/me.
    /// </summary>
    private async Task<bool> MembersViewAsync()
    {
        if (User.Identity?.IsAuthenticated != true) return false;
        if (User.IsInRole("Admin") || User.IsInRole("Secretary") || User.IsInRole("Treasurer")) return true;
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return false;
        var today = DateOnly.FromDateTime(DateTime.Today);
        return await db.Memberships.AnyAsync(x => x.Member.IdentityUserId == userId
            && x.Status == MembershipStatus.Active && x.Season.EndsOn >= today);
    }
}
