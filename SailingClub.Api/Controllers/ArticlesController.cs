using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

/// <summary>
/// Admins write articles on the Articles screen: documents kept in the app (not uploaded files), with an optional title and
/// sections, each with a sub-title, text and an optional picture. A menu item shows one (Website menus, "Show an article").
/// The text and sections are saved together; a picture is uploaded to a section once that section has been saved.
/// </summary>
[ApiController, Route("api/articles"), Authorize(Roles = "Admin")]
public class ArticlesController(ClubDbContext db, ILogger<ArticlesController> log) : ControllerBase
{
    [HttpGet]
    public async Task<List<ArticleSummaryDto>> List()
    {
        var usedBy = await UsedByAsync();
        var rows = await db.Articles.AsNoTracking()
            .Select(a => new { a.ArticleId, a.Title, a.Layout, Sections = a.Sections.Count, a.UpdatedAt }).ToListAsync();
        return rows.OrderBy(a => a.Title).ThenBy(a => a.ArticleId)
            .Select(a => new ArticleSummaryDto(a.ArticleId, a.Title, a.Layout, a.Sections, usedBy.GetValueOrDefault(a.ArticleId), a.UpdatedAt))
            .ToList();
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ArticleDto>> Get(int id)
    {
        var article = await db.Articles.AsNoTracking().Include(a => a.Sections).FirstOrDefaultAsync(a => a.ArticleId == id);
        if (article is null) return NotFound();
        return ToDto(article, (await UsedByAsync()).GetValueOrDefault(id));
    }

    [HttpPost]
    public async Task<ActionResult<ArticleDto>> Create(ArticleInput input)
    {
        var article = new Article();
        var problem = Apply(article, input);
        if (problem is not null) return problem;
        db.Articles.Add(article);
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(Get), new { id = article.ArticleId }, ToDto(article, 0));
    }

    /// <summary>Saves the title, layout and every section in order. Sections left out are deleted with their pictures.</summary>
    [HttpPut("{id:int}")]
    public async Task<ActionResult<ArticleDto>> Update(int id, ArticleInput input)
    {
        var article = await db.Articles.Include(a => a.Sections).FirstOrDefaultAsync(a => a.ArticleId == id);
        if (article is null) return NotFound();
        var problem = Apply(article, input);
        if (problem is not null) return problem;
        await db.SaveChangesAsync();
        return ToDto(article, (await UsedByAsync()).GetValueOrDefault(id));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var article = await db.Articles.FindAsync(id);
        if (article is null) return NotFound();
        if (await db.SiteMenuItems.AnyAsync(i => i.ArticleId == id))
            return Problem("A menu item shows this article. Change or delete that menu item first.", statusCode: 409);
        db.Articles.Remove(article);   // its sections and pictures go with it
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Adds or replaces a saved section's picture. Checked the same way as the home page pictures.</summary>
    [HttpPost("{id:int}/sections/{sectionId:int}/picture")]
    [RequestSizeLimit(SiteContentRules.MaxPictureBytes + 1024 * 1024)]   // the file plus room for the rest of the form
    [RequestFormLimits(MultipartBodyLengthLimit = SiteContentRules.MaxPictureBytes + 1024 * 1024)]
    public async Task<ActionResult<ArticleSectionDto>> UploadPicture(int id, int sectionId, [FromForm] string? description, IFormFile? file)
    {
        var section = await db.ArticleSections.Include(s => s.Picture).Include(s => s.Article)
            .FirstOrDefaultAsync(s => s.ArticleSectionId == sectionId && s.ArticleId == id);
        if (section is null) return Problem("This section has not been saved yet, or has been deleted. Save the article first.", statusCode: 404);

        var (data, contentType, fileName, text, problem) = await SiteContentRules.ReadPictureAsync(file, description);
        if (problem is not null) return Problem(problem, statusCode: 400);

        if (section.Picture is not null) db.ArticleSectionPictures.Remove(section.Picture);
        section.Picture = new ArticleSectionPicture { Data = data };
        section.PicturePublicId = Guid.NewGuid();   // a new link, so browsers do not keep showing the old picture
        section.PictureFileName = fileName;
        section.PictureContentType = contentType;
        section.PictureSize = data.Length;
        section.PictureDescription = text;
        section.Article.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        log.LogInformation("Article {ArticleId} section {SectionId} picture replaced ({Size} bytes)", id, sectionId, data.Length);
        return ToDto(section);
    }

    [HttpDelete("{id:int}/sections/{sectionId:int}/picture")]
    public async Task<ActionResult<ArticleSectionDto>> DeletePicture(int id, int sectionId)
    {
        var section = await db.ArticleSections.Include(s => s.Picture).Include(s => s.Article)
            .FirstOrDefaultAsync(s => s.ArticleSectionId == sectionId && s.ArticleId == id);
        if (section is null) return NotFound();
        ClearPicture(section);
        section.Article.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return ToDto(section);
    }

    /// <summary>Copies the form onto the article and its sections. Returns the problem to show, or null.</summary>
    private ObjectResult? Apply(Article article, ArticleInput input)
    {
        if (input.Sections.Count == 0) return Problem("Add at least one section.", statusCode: 400);
        for (var n = 0; n < input.Sections.Count; n++)
        {
            var s = input.Sections[n];
            if (string.IsNullOrWhiteSpace(s.Subtitle)) return Problem($"Give section {n + 1} a sub-title.", statusCode: 400);
            if (s.Id is int sid && article.Sections.All(x => x.ArticleSectionId != sid))
                return Problem("Someone else has changed this article. Reload it and make your changes again.", statusCode: 409);
        }
        if (input.Sections.Where(s => s.Id is not null).GroupBy(s => s.Id).Any(g => g.Count() > 1))
            return Problem("A section appears twice. Reload the article and try again.", statusCode: 400);

        article.Title = input.Title.Trim();
        article.Layout = Enum.IsDefined(input.Layout) ? input.Layout : ArticleLayout.Expanded;
        article.UpdatedAt = DateTime.UtcNow;

        var keep = input.Sections.Where(s => s.Id is not null).Select(s => s.Id!.Value).ToHashSet();
        foreach (var gone in article.Sections.Where(s => !keep.Contains(s.ArticleSectionId)).ToList())
        {
            article.Sections.Remove(gone);
            db.ArticleSections.Remove(gone);   // its picture goes with it (cascade)
        }
        for (var n = 0; n < input.Sections.Count; n++)
        {
            var s = input.Sections[n];
            var section = s.Id is int sid ? article.Sections.First(x => x.ArticleSectionId == sid) : new ArticleSection();
            if (s.Id is null) article.Sections.Add(section);
            section.SortOrder = n + 1;
            section.Subtitle = s.Subtitle.Trim();
            section.Body = s.Body.TrimEnd();
            if (section.PicturePublicId is not null)
            {
                section.PictureDescription = s.PictureDescription.Trim();
                if (section.PictureDescription.Length == 0)
                    return Problem($"Describe what the picture in \"{section.Subtitle}\" shows, for people who cannot see it.", statusCode: 400);
            }
        }
        return null;
    }

    private void ClearPicture(ArticleSection section)
    {
        if (section.Picture is not null) db.ArticleSectionPictures.Remove(section.Picture);
        section.Picture = null;
        section.PicturePublicId = null;
        section.PictureFileName = null;
        section.PictureContentType = null;
        section.PictureSize = 0;
        section.PictureDescription = "";
    }

    /// <summary>How many menu items show each article.</summary>
    private async Task<Dictionary<int, int>> UsedByAsync() =>
        await db.SiteMenuItems.Where(i => i.ArticleId != null).GroupBy(i => i.ArticleId!.Value)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);

    private static ArticleDto ToDto(Article a, int usedBy) => new(a.ArticleId, a.Title, a.Layout,
        a.Sections.OrderBy(s => s.SortOrder).ThenBy(s => s.ArticleSectionId).Select(ToDto).ToList(), usedBy, a.UpdatedAt);

    private static ArticleSectionDto ToDto(ArticleSection s) => new(s.ArticleSectionId, s.Subtitle, s.Body,
        SiteContentRules.ArticlePictureUrl(s.PicturePublicId, s.PictureFileName), s.PictureDescription, s.PictureFileName, s.PictureSize);
}
