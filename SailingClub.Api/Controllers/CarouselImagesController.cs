using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

/// <summary>The pictures that take turns behind the public home page, as edited on the Home page pictures screen.</summary>
[ApiController, Route("api/carousel-images"), Authorize(Roles = "Admin")]
public class CarouselImagesController(ClubDbContext db, ILogger<CarouselImagesController> log) : ControllerBase
{
    [HttpGet]
    public async Task<List<CarouselImageDto>> List() =>
        (await db.CarouselImages.AsNoTracking().OrderBy(c => c.SortOrder).ThenBy(c => c.CarouselImageId).ToListAsync())
            .Select(ToDto).ToList();

    [HttpPost]
    [RequestSizeLimit(SiteContentRules.MaxPictureBytes + 1024 * 1024)]   // the file plus room for the rest of the form
    [RequestFormLimits(MultipartBodyLengthLimit = SiteContentRules.MaxPictureBytes + 1024 * 1024)]
    public async Task<ActionResult<CarouselImageDto>> Upload([FromForm] string? description, IFormFile? file)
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

        var last = await db.CarouselImages.MaxAsync(c => (int?)c.SortOrder) ?? 0;
        var picture = new CarouselImage
        {
            PublicId = Guid.NewGuid(), Description = description, FileName = fileName.Length > 200 ? fileName[^200..] : fileName,
            ContentType = contentType, Size = data.Length, SortOrder = last + 1, UploadedAt = DateTime.UtcNow,
            File = new CarouselImageFile { Data = data }
        };
        db.CarouselImages.Add(picture);
        await db.SaveChangesAsync();
        log.LogInformation("Carousel picture {PictureId} uploaded ({Size} bytes)", picture.CarouselImageId, picture.Size);
        return CreatedAtAction(nameof(List), ToDto(picture));
    }

    /// <summary>Changes the description or whether the picture is shown. The picture itself cannot be changed: upload a new one.</summary>
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, CarouselImageInput input)
    {
        var picture = await db.CarouselImages.FindAsync(id);
        if (picture is null) return NotFound();
        picture.Description = input.Description.Trim();
        if (picture.Description.Length == 0) return Problem("Describe what the picture shows, for people who cannot see it.", statusCode: 400);
        picture.IsVisible = input.IsVisible;
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Swaps the picture with the one before or after it.</summary>
    [HttpPost("{id:int}/move")]
    public async Task<IActionResult> Move(int id, MoveCarouselImageRequest request)
    {
        var all = await db.CarouselImages.OrderBy(c => c.SortOrder).ThenBy(c => c.CarouselImageId).ToListAsync();
        var at = all.FindIndex(c => c.CarouselImageId == id);
        if (at < 0) return NotFound();
        for (var n = 0; n < all.Count; n++) all[n].SortOrder = n + 1;   // tidy any gaps or ties first
        var other = request.Up ? at - 1 : at + 1;
        if (other < 0 || other >= all.Count) return NoContent();   // already first or last
        (all[at].SortOrder, all[other].SortOrder) = (all[other].SortOrder, all[at].SortOrder);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var picture = await db.CarouselImages.FindAsync(id);
        if (picture is null) return NotFound();
        db.CarouselImages.Remove(picture);   // its file row goes with it (cascade)
        await db.SaveChangesAsync();
        return NoContent();
    }

    private static CarouselImageDto ToDto(CarouselImage c) =>
        new(c.CarouselImageId, c.Description, c.FileName, c.Size, c.SortOrder, c.IsVisible, c.UploadedAt, SiteContentRules.PictureUrl(c));
}
