using System.Text.Json;
namespace SailingClub.Api;

/// <summary>
/// The boat park plan, <c>wwwroot/data/boat-park-map.json</c>: where every space is, by its code, with the area it is in.
/// The Boat park map page draws the same file, so a space added to or moved on the plan is changed there and nowhere else;
/// then "Match spaces to the map" on the Storage screen brings the storage spaces in the database into line with it.
/// </summary>
public static class BoatParkMap
{
    public const string FilePath = "data/boat-park-map.json";

    /// <summary>Rack: the space is a rack holding a list of boats ("rack": true on the plan).</summary>
    public record Space(string Code, string Area, bool Rack = false);
    private record Plan(List<Space> Slots);

    public static async Task<List<Space>> SpacesAsync(IWebHostEnvironment env)
    {
        var file = env.WebRootFileProvider.GetFileInfo(FilePath);
        if (!file.Exists) throw new InvalidOperationException($"The boat park plan wwwroot/{FilePath} is missing.");
        await using var stream = file.CreateReadStream();
        var plan = await JsonSerializer.DeserializeAsync<Plan>(stream, JsonSerializerOptions.Web)
            ?? throw new InvalidOperationException($"The boat park plan wwwroot/{FilePath} is empty.");
        return plan.Slots;
    }
}
