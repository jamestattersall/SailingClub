using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

/// <summary>
/// The Club Office's part of the membership information page (#/signup): its picture and paragraph of text, as edited on the
/// Membership information screen. The membership types and boat fees on that page come from their own screens.
/// </summary>
[ApiController, Route("api/join-page"), Authorize(Roles = "Admin")]
public class JoinPageController(ClubDbContext db, ILogger<JoinPageController> log) : ControllerBase
{
    [HttpGet]
    public async Task<JoinPageAdminDto> Get()
    {
        var p = await db.JoinPages.AsNoTracking()
            .Select(x => new { x.Text, x.PictureDescription, x.PicturePublicId, x.PictureFileName, x.PictureSize, x.UpdatedAt })
            .FirstOrDefaultAsync();
        return p is null ? new JoinPageAdminDto("", "", null, null, 0, null)
            : new JoinPageAdminDto(p.Text, p.PictureDescription, SiteContentRules.JoinPictureUrl(p.PicturePublicId, p.PictureFileName),
                p.PictureFileName, p.PictureSize, p.UpdatedAt);
    }

    /// <summary>Saves the text and the picture's description.</summary>
    [HttpPut]
    public async Task<ActionResult<JoinPageAdminDto>> Update(JoinPageInput input)
    {
        var page = await PageAsync();
        page.Text = input.Text.Trim();
        page.PictureDescription = input.PictureDescription.Trim();
        if (page.PicturePublicId is not null && page.PictureDescription.Length == 0)
            return Problem("Describe what the picture shows, for people who cannot see it.", statusCode: 400);
        page.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return await Get();
    }

    /// <summary>Replaces the picture. Checked the same way as the home page pictures.</summary>
    [HttpPost("picture")]
    [RequestSizeLimit(SiteContentRules.MaxPictureBytes + 1024 * 1024)]   // the file plus room for the rest of the form
    [RequestFormLimits(MultipartBodyLengthLimit = SiteContentRules.MaxPictureBytes + 1024 * 1024)]
    public async Task<ActionResult<JoinPageAdminDto>> UploadPicture([FromForm] string? description, IFormFile? file)
    {
        if (file is null || file.Length == 0) return Problem("Choose a picture to upload.", statusCode: 400);
        if (file.Length > SiteContentRules.MaxPictureBytes)
            return Problem($"The picture is too big. The limit is {SiteContentRules.MaxPictureBytes / 1024 / 1024} MB.", statusCode: 400);

        var fileName = Path.GetFileName(file.FileName);
        if (!SiteContentRules.PictureTypes.TryGetValue(Path.GetExtension(fileName), out var contentType))
            return Problem("That type of file cannot be used. Use a JPG, PNG or WebP picture.", statusCode: 400);

        description = description?.Trim() ?? "";
        if (description.Length == 0) return Problem("Describe what the picture shows, for people who cannot see it.", statusCode: 400);
        if (description.Length > 200) return Problem("Keep the description to 200 characters.", statusCode: 400);

        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer);
        var data = buffer.ToArray();
        if (!SiteContentRules.LooksLikePicture(data, contentType))
            return Problem("That file is not a working JPG, PNG or WebP picture.", statusCode: 400);

        var page = await PageAsync(withPicture: true);
        if (page.Picture is not null) db.JoinPagePictures.Remove(page.Picture);
        page.Picture = new JoinPagePicture { Data = data };
        page.PicturePublicId = Guid.NewGuid();   // a new link, so browsers do not keep showing the old picture
        page.PictureFileName = fileName.Length > 200 ? fileName[^200..] : fileName;
        page.PictureContentType = contentType;
        page.PictureSize = data.Length;
        page.PictureDescription = description;
        page.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        log.LogInformation("Membership information picture replaced ({Size} bytes)", data.Length);
        return await Get();
    }

    /// <summary>Takes the picture off the page.</summary>
    [HttpDelete("picture")]
    public async Task<ActionResult<JoinPageAdminDto>> DeletePicture()
    {
        var page = await PageAsync(withPicture: true);
        if (page.Picture is not null) db.JoinPagePictures.Remove(page.Picture);
        page.PicturePublicId = null;
        page.PictureFileName = null;
        page.PictureContentType = null;
        page.PictureSize = 0;
        page.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return await Get();
    }

    /// <summary>The page's single row, created if it is missing. The picture's bytes are only loaded when asked for.</summary>
    private async Task<JoinPageContent> PageAsync(bool withPicture = false)
    {
        IQueryable<JoinPageContent> query = withPicture ? db.JoinPages.Include(x => x.Picture) : db.JoinPages;
        var page = await query.OrderBy(x => x.JoinPageContentId).FirstOrDefaultAsync();
        if (page is null) { page = new JoinPageContent(); db.JoinPages.Add(page); }
        return page;
    }
}
