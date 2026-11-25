using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

/// <summary>
/// Documents admins upload for the public site (constitution, sailing instructions, forms). Anyone with the link can open
/// them, so nothing private belongs here.
/// </summary>
[ApiController, Route("api/site-documents"), Authorize(Roles = "Admin")]
public class SiteDocumentsController(ClubDbContext db, ILogger<SiteDocumentsController> log) : ControllerBase
{
    [HttpGet]
    public async Task<List<SiteDocumentDto>> List()
    {
        var docs = await db.SiteDocuments.AsNoTracking().OrderBy(d => d.Title).ToListAsync();
        var usage = await db.SiteMenuItems.Where(i => i.SiteDocumentId != null)
            .GroupBy(i => i.SiteDocumentId!.Value).Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count);
        return docs.Select(d => ToDto(d, usage.GetValueOrDefault(d.SiteDocumentId))).ToList();
    }

    [HttpPost]
    [RequestSizeLimit(SiteContentRules.MaxDocumentBytes + 1024 * 1024)]   // the file plus room for the rest of the form
    [RequestFormLimits(MultipartBodyLengthLimit = SiteContentRules.MaxDocumentBytes + 1024 * 1024)]
    public async Task<ActionResult<SiteDocumentDto>> Upload([FromForm] string? title, IFormFile? file)
    {
        if (file is null || file.Length == 0) return Problem("Choose a file to upload.", statusCode: 400);
        if (file.Length > SiteContentRules.MaxDocumentBytes)
            return Problem($"The file is too big. The limit is {SiteContentRules.MaxDocumentBytes / 1024 / 1024} MB.", statusCode: 400);

        var fileName = Path.GetFileName(file.FileName);
        if (!SiteContentRules.DocumentTypes.TryGetValue(Path.GetExtension(fileName), out var contentType))
            return Problem("That type of file cannot be uploaded. Use PDF, Word, Excel, PowerPoint, OpenDocument, text, CSV or an image (JPG, PNG, GIF).", statusCode: 400);

        title = string.IsNullOrWhiteSpace(title) ? Path.GetFileNameWithoutExtension(fileName) : title.Trim();
        if (title.Length > 120) return Problem("Keep the title to 120 characters.", statusCode: 400);

        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer);
        var doc = new SiteDocument
        {
            PublicId = Guid.NewGuid(), Title = title, FileName = fileName.Length > 200 ? fileName[^200..] : fileName,
            ContentType = contentType, Size = file.Length, UploadedAt = DateTime.UtcNow,
            File = new SiteDocumentFile { Data = buffer.ToArray() }
        };
        db.SiteDocuments.Add(doc);
        await db.SaveChangesAsync();
        log.LogInformation("Site document {DocumentId} \"{Title}\" uploaded ({Size} bytes)", doc.SiteDocumentId, doc.Title, doc.Size);
        return CreatedAtAction(nameof(List), ToDto(doc, 0));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var doc = await db.SiteDocuments.FindAsync(id);
        if (doc is null) return NotFound();
        var usedBy = await db.SiteMenuItems.Where(i => i.SiteDocumentId == id).Select(i => i.Label).ToListAsync();
        if (usedBy.Count > 0)
            return Problem($"This document is used by the menu item{(usedBy.Count == 1 ? "" : "s")} {string.Join(", ", usedBy.Select(l => $"\"{l}\""))}. Change {(usedBy.Count == 1 ? "it" : "them")} first.", statusCode: 409);
        db.SiteDocuments.Remove(doc);   // its file row goes with it (cascade)
        await db.SaveChangesAsync();
        return NoContent();
    }

    private static SiteDocumentDto ToDto(SiteDocument d, int usedBy) =>
        new(d.SiteDocumentId, d.Title, d.FileName, d.ContentType, d.Size, d.UploadedAt, SiteContentRules.DocumentUrl(d), usedBy);
}
