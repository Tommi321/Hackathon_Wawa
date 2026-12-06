using System.Text.Json;

namespace Hackathon_Wawa.Api.Corridor;

public sealed class CorridorMapData(IConfiguration configuration)
{
    public bool IsDemo => configuration.GetValue<bool>("Corridor:UseDemoData");

    private string? PackFile => IsDemo
        ? Path.Combine(AppContext.BaseDirectory, "Corridor", "warsaw.json")
        : configuration["Corridor:PackFile"];

    public async Task<JsonDocument?> LoadAsync(CancellationToken cancellationToken)
    {
        if (PackFile is not { Length: > 0 } path || !File.Exists(path))
            return null;

        await using var stream = File.OpenRead(path);
        return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
    }

    public static bool Contains(JsonElement pack, GeoPoint point)
    {
        var bounds = pack.GetProperty("bbox");
        return point.Lon >= bounds[0].GetDouble() && point.Lat >= bounds[1].GetDouble() &&
               point.Lon <= bounds[2].GetDouble() && point.Lat <= bounds[3].GetDouble();
    }

    public static IEnumerable<CorridorPoi> Destinations(JsonElement pack)
    {
        foreach (var feature in pack.GetProperty("poi").GetProperty("features").EnumerateArray())
        {
            var properties = feature.GetProperty("properties");
            var kind = properties.GetProperty("kind").GetString();
            if (kind is not ("shelter" or "hospital"))
                continue;

            yield return new(properties.GetProperty("id").GetString()!,
                properties.GetProperty("name").GetString()!, kind,
                GeoPoint.Read(feature.GetProperty("geometry").GetProperty("coordinates")));
        }
    }
}
