using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Hackathon_Wawa.Api.Corridor;

public sealed class CorridorRouting(HttpClient http, IConfiguration config)
{
    private Uri? Endpoint => Uri.TryCreate(config["Corridor:ValhallaRouteUrl"], UriKind.Absolute, out var uri) &&
        (uri.Scheme == "https" || uri.Scheme == "http" && uri.IsLoopback) ? uri : null;

    public bool Configured => Endpoint is not null;

    public async Task<CorridorRoute?> FindAsync(GeoPoint position, IReadOnlyList<HazardZone> zones, JsonElement pack,
        CancellationToken cancellationToken, CorridorPoi? destination = null)
    {
        var endpoint = Endpoint ?? throw new InvalidOperationException("Brak konfiguracji silnika tras.");
        CorridorRoute? best = null;
        var failures = 0;
        var rings = zones.Select(zone => zone.Ring).ToArray();
        var vertexLimit = config.GetValue<int?>("Corridor:ValhallaPolygonVertexLimit") ?? 100;
        var exclusions = BuildExclusions(rings, vertexLimit);
        var candidates = destination is null ? CorridorMapData.Destinations(pack) : [destination];
        foreach (var target in candidates.OrderBy(item => position.DistanceTo(item.Location)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!CorridorMapData.Contains(pack, target.Location) ||
                rings.Any(ring => CorridorGeometry.Contains(target.Location, ring)))
                continue;

            try
            {
                var route = await ReadRouteAsync(endpoint, position, target, rings, exclusions, pack, cancellationToken);
                if (route is not null && (best is null || route.DistanceMeters < best.DistanceMeters))
                    best = route;
            }
            catch (Exception error) when (error is HttpRequestException or JsonException or InvalidOperationException
                or KeyNotFoundException || error is OperationCanceledException && !cancellationToken.IsCancellationRequested)
            {
                failures++;
            }
        }

        if (failures != 0)
            throw new HttpRequestException("Silnik tras nie zwr�ci� pe�nych wynik�w.");
        return best;
    }

    internal static double[][][] BuildExclusions(double[][][] rings, int limit)
    {
        if (rings.Sum(ring => ring.Length) <= limit)
            return rings;

        // Every buffer is an affine image of a 48-sided ring. Circumscribe it when reducing vertices.
        var sides = new[] { 24, 16, 12, 8, 6, 4 }.FirstOrDefault(count => (count + 1) * rings.Length <= limit);
        if (sides == 0)
            throw new HttpRequestException("Zbyt wiele aktywnych stref dla silnika tras.");

        return rings.Select(ring =>
        {
            var step = (ring.Length - 1) / sides;
            var centerLon = (ring[0][0] + ring[(ring.Length - 1) / 2][0]) / 2;
            var centerLat = (ring[0][1] + ring[(ring.Length - 1) / 2][1]) / 2;
            var scale = 1 / Math.Cos(Math.PI / sides);
            return Enumerable.Range(0, sides + 1).Select(index => new[]
            {
                centerLon + (ring[index * step][0] - centerLon) * scale,
                centerLat + (ring[index * step][1] - centerLat) * scale
            }).ToArray();
        }).ToArray();
    }

    private async Task<CorridorRoute?> ReadRouteAsync(Uri endpoint, GeoPoint start, CorridorPoi target,
        double[][][] rings, double[][][] exclusions, JsonElement pack, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync(endpoint, new
        {
            locations = new[] { new { lat = start.Lat, lon = start.Lon },
                new { lat = target.Location.Lat, lon = target.Location.Lon } },
            costing = "pedestrian",
            costing_options = new { pedestrian = new { shortest = true } },
            exclude_polygons = exclusions,
            shape_format = "polyline6",
            directions_type = "none"
        }, cancellationToken);

        if (response.StatusCode == HttpStatusCode.BadRequest)
        {
            using var error = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(cancellationToken));
            if (error.RootElement.TryGetProperty("error_code", out var code) &&
                code.TryGetInt32(out var number) && number is 170 or 171 or 442)
                return null;
        }
        response.EnsureSuccessStatusCode();

        using var json = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(cancellationToken));
        var shape = json.RootElement.GetProperty("trip").GetProperty("legs").EnumerateArray()
            .SelectMany(leg => Decode(leg.GetProperty("shape").GetString() ?? "")).ToList();
        if (shape.Count < 2 || shape.Any(point => !CorridorMapData.Contains(pack, point)) ||
            shape[0].DistanceTo(start) > 80 || shape[^1].DistanceTo(target.Location) > 80)
            return null;

        var checkedShape = new List<GeoPoint> { start };
        checkedShape.AddRange(shape);
        checkedShape.Add(target.Location);
        if (rings.Any(ring => CorridorGeometry.Intersects(checkedShape, ring)))
            return null;

        var distance = checkedShape.Zip(checkedShape.Skip(1), (a, b) => a.DistanceTo(b)).Sum();
        return new(target, shape, distance);
    }

    private static IEnumerable<GeoPoint> Decode(string shape)
    {
        var index = 0;
        var latitude = 0;
        var longitude = 0;
        while (index < shape.Length)
        {
            latitude += ReadDelta(shape, ref index);
            longitude += ReadDelta(shape, ref index);
            yield return new(latitude / 1e6, longitude / 1e6);
        }
    }

    private static int ReadDelta(string shape, ref int index)
    {
        var result = 0;
        for (var shift = 0; shift <= 25 && index < shape.Length; shift += 5)
        {
            var value = shape[index++] - 63;
            if (value is < 0 or > 63)
                break;
            result |= (value & 31) << shift;
            if (value < 32)
                return (result & 1) == 0 ? result >> 1 : ~(result >> 1);
        }

        throw new JsonException("Nieprawidłowa geometria trasy.");
    }
}
