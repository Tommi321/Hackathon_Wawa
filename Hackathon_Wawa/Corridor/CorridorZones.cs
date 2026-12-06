using Hackathon_Wawa.Api.Data;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace Hackathon_Wawa.Api.Corridor;

public sealed class CorridorZones(ReportDbContext db, CorridorMapData maps, CorridorWeather weather)
{
    public async Task<IReadOnlyList<HazardZone>> LoadAsync(JsonElement pack, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var bounds = pack.GetProperty("bbox");
        var west = bounds[0].GetDouble() - .05;
        var south = bounds[1].GetDouble() - .05;
        var east = bounds[2].GetDouble() + .05;
        var north = bounds[3].GetDouble() + .05;
        var hazards = await db.StoredReports.AsNoTracking()
            .Where(item => item.ExpiresAt > now &&
                item.ModerationStatus != "RESOLVED" && item.ModerationStatus != "FALSE_REPORT" &&
                item.Latitude >= south && item.Latitude <= north &&
                item.Longitude >= west && item.Longitude <= east)
            .Select(item => new { item.Id, item.PublicId, item.CategoryId, item.Latitude, item.Longitude, item.ExpiresAt,
                item.ConfirmationsCount, item.DenialsCount, item.ModerationStatus })
            .ToListAsync(cancellationToken);

        var zones = new List<HazardZone>();
        foreach (var item in hazards)
        {
            var point = new GeoPoint(item.Latitude, item.Longitude);
            var kind = item.CategoryId switch { 2 => "fire", 5 => "chemical", 6 => "flood", _ => "report" };
            var needsWind = kind is "fire" or "chemical";
            var wind = needsWind ? await weather.ReadAsync(point, cancellationToken) : null;
            zones.Add(new(item.PublicId, kind, item.ExpiresAt, needsWind && wind is null,
                CorridorGeometry.CreateBuffer(point, kind, wind), point, item.Id,
                item.ModerationStatus == "VERIFIED" || item.ConfirmationsCount > Math.Max(2, item.DenialsCount)));
        }

        if (maps.IsDemo && pack.TryGetProperty("hazards", out var demo))
        {
            foreach (var feature in demo.GetProperty("features").EnumerateArray())
            {
                var point = GeoPoint.Read(feature.GetProperty("geometry").GetProperty("coordinates"));
                var properties = feature.GetProperty("properties");
                var kind = properties.GetProperty("kind").GetString()!;
                var wind = kind == "flood" ? null : new WindReading(
                    properties.GetProperty("windSpeed").GetDouble(), properties.GetProperty("windFrom").GetDouble());
                zones.Add(new(properties.GetProperty("id").GetGuid(), kind, DateTime.MaxValue, false,
                    CorridorGeometry.CreateBuffer(point, kind, wind), point));
            }
        }

        return zones;
    }
}
