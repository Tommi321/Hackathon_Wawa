using Hackathon_Wawa.Api.Corridor;
using Hackathon_Wawa.Api.Services.Routing;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RoutePoint = Hackathon_Wawa.Api.Services.Routing.GeoPoint;
using ZonePoint = Hackathon_Wawa.Api.Corridor.GeoPoint;

namespace Hackathon_Wawa.Api.Controllers;

[ApiController]
[Route("api/korytarz")]
public class KorytarzController(IRoutingEngine engine, CorridorMapData maps, CorridorZones zones) : ControllerBase
{
    [EnableRateLimiting("korytarz")]
    [HttpPost("trasa")]
    public async Task<IActionResult> Trasa(RouteRequest request, CancellationToken ct)
    {
        using var pack = await maps.LoadAsync(ct);
        if (pack is null)
            return StatusCode(503, new { message = "Brak pakietu danych o zagrożeniach." });

        var active = await zones.LoadAsync(pack.RootElement, ct);
        var rings = active.Select(zone => zone.Ring).ToArray();
        var start = ToZonePoint(request.Start);
        if (!CorridorMapData.Contains(pack.RootElement, start))
            return BadRequest(new { message = "Start leży poza obszarem pakietu mapy." });
        if (rings.Any(ring => CorridorGeometry.Contains(start, ring)))
            return Conflict(new { message = "Start znajduje się w zgłoszonej strefie." });
        if (active.Any(zone => zone.WindUnavailable))
            return StatusCode(503, new { message = "Brak aktualnych danych o wietrze. Nie można sprawdzić trasy." });

        try
        {
            var exclusions = CorridorRouting.BuildExclusions(rings, 100)
                .Select(ring => (IReadOnlyList<RoutePoint>)ring.Select(point => new RoutePoint(point[1], point[0])).ToArray())
                .ToArray();
            RouteResult? best = null;
            foreach (var target in request.Cele.Take(3))
            {
                var end = new ZonePoint(target.Lat, target.Lng);
                if (!CorridorMapData.Contains(pack.RootElement, end) || start.DistanceTo(end) < 1 ||
                    rings.Any(ring => CorridorGeometry.Contains(end, ring)))
                    continue;

                var route = await engine.RouteAsync(request.Start, target, exclusions, request.Profil, ct);
                if (route is null || route.Punkty.Count < 2)
                    continue;

                var shape = route.Punkty.Select(ToZonePoint).Prepend(start).Append(end).ToArray();
                if (shape[1].DistanceTo(start) > 80 || shape[^2].DistanceTo(end) > 80 ||
                    shape.Any(p => !CorridorMapData.Contains(pack.RootElement, p)) ||
                    rings.Any(ring => CorridorGeometry.Intersects(shape, ring)))
                    continue;

                if (best is null || route.DystansM < best.DystansM)
                    best = route;
            }

            return best is not null ? Ok(best) :
                UnprocessableEntity(new { message = "Brak trasy omijającej aktywne strefy. Wybierz inny cel." });
        }
        catch (Exception error) when (error is HttpRequestException or System.Text.Json.JsonException or KeyNotFoundException ||
                                      error is OperationCanceledException && !ct.IsCancellationRequested)
        {
            return StatusCode(503, new { message = "Silnik tras chwilowo nie może sprawdzić drogi." });
        }
    }

    private static ZonePoint ToZonePoint(RoutePoint point) => new(point.Lat, point.Lng);
}
