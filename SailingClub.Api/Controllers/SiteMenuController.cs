using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

/// <summary>
/// Admins edit the menus: the public site's top-level menus along the top (at most four) or down the left, and the club
/// office side panel menu, each with sub-items. A public item can show a page of text, go to a web address, open an uploaded
/// document or show an article; a club office item goes to a page of the app (#/...) or only opens its sub-items.
/// </summary>
[ApiController, Route("api/site-menu"), Authorize(Roles = "Admin")]
public class SiteMenuController(ClubDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<List<SiteMenuItemDto>> List() =>
        (await db.SiteMenuItems.AsNoTracking().OrderBy(i => i.SortOrder).ThenBy(i => i.SiteMenuItemId).ToListAsync())
            .Select(ToDto).ToList();

    [HttpPost]
    public async Task<ActionResult<SiteMenuItemDto>> Create(SiteMenuItemInput input)
    {
        var all = await db.SiteMenuItems.ToListAsync();
        var item = new SiteMenuItem();
        var problem = await ValidateAsync(input, item, all);
        if (problem is not null) return problem;

        Apply(item, input, all);
        item.SortOrder = NextSortOrder(all, item);
        db.SiteMenuItems.Add(item);
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(List), ToDto(item));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<SiteMenuItemDto>> Update(int id, SiteMenuItemInput input)
    {
        var all = await db.SiteMenuItems.ToListAsync();
        var item = all.FirstOrDefault(i => i.SiteMenuItemId == id);
        if (item is null) return NotFound();
        var problem = await ValidateAsync(input, item, all);
        if (problem is not null) return problem;

        var moved = item.ParentId != input.ParentId || (input.ParentId is null && item.Placement != input.Placement);
        Apply(item, input, all);
        if (moved) item.SortOrder = NextSortOrder(all, item);   // goes to the end of its new menu
        await db.SaveChangesAsync();
        return ToDto(item);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var item = await db.SiteMenuItems.FindAsync(id);
        if (item is null) return NotFound();
        if (await db.SiteMenuItems.AnyAsync(i => i.ParentId == id))
            return Problem("This menu has sub-items. Delete or move them first.", statusCode: 409);
        db.SiteMenuItems.Remove(item);
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Swaps the item with the one above or below it in the same menu.</summary>
    [HttpPost("{id:int}/move")]
    public async Task<IActionResult> Move(int id, MoveMenuItemRequest request)
    {
        var all = await db.SiteMenuItems.ToListAsync();
        var item = all.FirstOrDefault(i => i.SiteMenuItemId == id);
        if (item is null) return NotFound();

        var siblings = Siblings(all, item).OrderBy(i => i.SortOrder).ThenBy(i => i.SiteMenuItemId).ToList();
        for (var n = 0; n < siblings.Count; n++) siblings[n].SortOrder = n + 1;   // tidy any gaps or ties first
        var at = siblings.IndexOf(item);
        var other = request.Up ? at - 1 : at + 1;
        if (other < 0 || other >= siblings.Count) return NoContent();   // already first or last
        (siblings[at].SortOrder, siblings[other].SortOrder) = (siblings[other].SortOrder, siblings[at].SortOrder);
        await db.SaveChangesAsync();
        return NoContent();
    }

    private async Task<ObjectResult?> ValidateAsync(SiteMenuItemInput input, SiteMenuItem item, List<SiteMenuItem> all)
    {
        if (string.IsNullOrWhiteSpace(input.Label)) return Problem("Give the menu item a name.", statusCode: 400);

        switch (input.Kind)
        {
            case MenuItemKind.Url:
                var url = input.Url?.Trim() ?? "";
                if (url.Length == 0) return Problem("Enter the web address the menu item goes to.", statusCode: 400);
                if (!SiteContentRules.IsAllowedUrl(url))
                    return Problem("Enter a full web address starting https://, an email address starting mailto:, or a page of this site starting #/.", statusCode: 400);
                break;
            case MenuItemKind.Document:
                if (input.SiteDocumentId is not int docId || !await db.SiteDocuments.AnyAsync(d => d.SiteDocumentId == docId))
                    return Problem("Choose the document the menu item opens.", statusCode: 400);
                break;
            case MenuItemKind.Article:
                if (input.ArticleId is not int articleId || !await db.Articles.AnyAsync(a => a.ArticleId == articleId))
                    return Problem("Choose the article the menu item shows.", statusCode: 400);
                break;
            case MenuItemKind.Page:
                if (string.IsNullOrWhiteSpace(input.Content)) return Problem("Write the text for this page.", statusCode: 400);
                break;
        }
        if (input.ShowOnHomePage && input.Kind != MenuItemKind.Page)
            return Problem("Only a page of text can be shown on the home page.", statusCode: 400);

        // The club office menu only holds links to pages of the app, and menus of them (with any sub-items it brings along).
        if (PlacementFor(input, all) == MenuPlacement.Office)
        {
            if (!IsOfficeKind(input.Kind, input.Url))
                return Problem("A club office menu item goes to a page of the app, such as #/members, or just opens its sub-items.", statusCode: 400);
            if (item.SiteMenuItemId != 0 && Below(all, item.SiteMenuItemId).Any(i => !IsOfficeKind(i.Kind, i.Url)))
                return Problem("Some of its sub-items show pages, documents or articles, which the club office menu cannot hold. Move them out first.", statusCode: 400);
        }

        // Where it goes: an existing parent, never itself or one of its own sub-items, and not too deep.
        var depthBelow = item.SiteMenuItemId == 0 ? 0 : Height(all, item.SiteMenuItemId);
        if (input.ParentId is int parentId)
        {
            var parent = all.FirstOrDefault(i => i.SiteMenuItemId == parentId);
            if (parent is null) return Problem("The menu chosen to hold this item no longer exists.", statusCode: 400);
            if (item.SiteMenuItemId != 0 && (parentId == item.SiteMenuItemId || IsUnder(all, parentId, item.SiteMenuItemId)))
                return Problem("A menu item cannot go inside itself or one of its own sub-items.", statusCode: 400);
            if (Depth(all, parentId) + 1 + depthBelow > SiteContentRules.MaxDepth)
                return Problem($"Menus can be at most {SiteContentRules.MaxDepth} levels deep (a top-level menu and {SiteContentRules.MaxDepth - 1} levels below it).", statusCode: 400);
        }
        else if (input.Placement == MenuPlacement.Top && input.IsVisible)
        {
            var others = all.Count(i => i.ParentId is null && i.Placement == MenuPlacement.Top && i.IsVisible && i.SiteMenuItemId != item.SiteMenuItemId);
            if (others >= SiteContentRules.MaxTopMenus)
                return Problem($"There is only room for {SiteContentRules.MaxTopMenus} menus along the top. Hide one, or put this menu on the left.", statusCode: 409);
        }
        return null;
    }

    private static void Apply(SiteMenuItem item, SiteMenuItemInput input, List<SiteMenuItem> all)
    {
        item.ParentId = input.ParentId;
        item.Label = input.Label.Trim();
        item.Placement = PlacementFor(input, all);   // a sub-item takes its top-level menu's
        item.IsVisible = input.IsVisible;
        item.MembersOnly = item.Placement != MenuPlacement.Office && input.MembersOnly;   // the office is staff only anyway
        item.Kind = input.Kind;
        // Keep only what the chosen kind uses, so stale links and text do not linger.
        item.Url = input.Kind == MenuItemKind.Url ? input.Url!.Trim() : null;
        item.SiteDocumentId = input.Kind == MenuItemKind.Document ? input.SiteDocumentId : null;
        item.ArticleId = input.Kind == MenuItemKind.Article ? input.ArticleId : null;
        item.Content = input.Kind == MenuItemKind.Page ? input.Content : null;
        item.ShowOnHomePage = input.Kind == MenuItemKind.Page && input.ShowOnHomePage;
        if (item.ShowOnHomePage)   // only one home page
            foreach (var other in all.Where(i => i.ShowOnHomePage && i != item)) other.ShowOnHomePage = false;
    }

    /// <summary>Where the item will sit: its own placement for a top-level menu, otherwise its top-level menu's.</summary>
    private static MenuPlacement PlacementFor(SiteMenuItemInput input, List<SiteMenuItem> all)
    {
        if (input.ParentId is not int parentId) return input.Placement;
        var top = all.FirstOrDefault(i => i.SiteMenuItemId == parentId);
        for (var guard = 0; top?.ParentId is int up && guard <= SiteContentRules.MaxDepth; guard++)
            top = all.FirstOrDefault(i => i.SiteMenuItemId == up);
        return top?.Placement ?? input.Placement;
    }

    private static bool IsOfficeKind(MenuItemKind kind, string? url) =>
        kind == MenuItemKind.None || (kind == MenuItemKind.Url && url?.Trim().StartsWith("#/") == true);

    /// <summary>Every item below the given one, at any depth.</summary>
    private static IEnumerable<SiteMenuItem> Below(List<SiteMenuItem> all, int id, int guard = 0) =>
        guard > SiteContentRules.MaxDepth ? [] :
        all.Where(i => i.ParentId == id).SelectMany(i => Below(all, i.SiteMenuItemId, guard + 1).Prepend(i));

    private static IEnumerable<SiteMenuItem> Siblings(List<SiteMenuItem> all, SiteMenuItem item) =>
        all.Where(i => i.ParentId == item.ParentId && (item.ParentId is not null || i.Placement == item.Placement));

    private static int NextSortOrder(List<SiteMenuItem> all, SiteMenuItem item) =>
        Siblings(all, item).Where(i => i != item).Select(i => i.SortOrder).DefaultIfEmpty(0).Max() + 1;

    /// <summary>1 for a top-level menu, 2 for its sub-items, and so on.</summary>
    private static int Depth(List<SiteMenuItem> all, int id)
    {
        var depth = 0;
        for (int? cur = id; cur is int c && depth <= SiteContentRules.MaxDepth; depth++)
            cur = all.FirstOrDefault(i => i.SiteMenuItemId == c)?.ParentId;
        return depth;
    }

    /// <summary>How many levels of sub-items sit below the item (0 when it has none).</summary>
    private static int Height(List<SiteMenuItem> all, int id, int guard = 0) =>
        guard > SiteContentRules.MaxDepth ? 0 :
        all.Where(i => i.ParentId == id).Select(i => 1 + Height(all, i.SiteMenuItemId, guard + 1)).DefaultIfEmpty(0).Max();

    /// <summary>True when <paramref name="id"/> sits somewhere below <paramref name="ancestorId"/>.</summary>
    private static bool IsUnder(List<SiteMenuItem> all, int id, int ancestorId)
    {
        var cur = all.FirstOrDefault(i => i.SiteMenuItemId == id)?.ParentId;
        for (var guard = 0; cur is int c && guard <= SiteContentRules.MaxDepth; guard++)
        {
            if (c == ancestorId) return true;
            cur = all.FirstOrDefault(i => i.SiteMenuItemId == c)?.ParentId;
        }
        return false;
    }

    private static SiteMenuItemDto ToDto(SiteMenuItem i) => new(i.SiteMenuItemId, i.ParentId, i.Label, i.SortOrder, i.Placement,
        i.IsVisible, i.Kind, i.Url, i.SiteDocumentId, i.ArticleId, i.Content, i.ShowOnHomePage, i.MembersOnly);
}
