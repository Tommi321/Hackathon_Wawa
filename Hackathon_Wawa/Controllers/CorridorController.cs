using System.ComponentModel.DataAnnotations;
using Hackathon_Wawa.Api.Corridor;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Hackathon_Wawa.Api.Controllers;

[ApiController]
[Route("api/corridor")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CorridorController(CorridorMapData maps, CorridorZones zones, CorridorRouting routing,
    CorridorPlaceSearch places) : ControllerBase
{
    [EnableRateLimiting("PlaceSearch")]
    [HttpPost("places")]
    public async Task<IActionResult> Places(PlaceRequest request, CancellationToken cancellationToken)
    {
        using var pack = await maps.LoadAsync(cancellationToken);
        if (pack is null)
            return NotFound();
        if (request.Query.Trim().Length < 2)
            return BadRequest(new { message = "Wpisz przynajmniej dwa znaki." });
        try
        {
            return Ok(await places.SearchAsync(request.Query.Trim(), pack.RootElement, cancellationToken));
        }
        catch (Exception error) when (error is HttpRequestException or System.Text.Json.JsonException or KeyNotFoundException
            || error is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return StatusCode(503, new { message = "Wyszukiwanie adresów jest chwilowo niedostępne." });
        }
    }

    [HttpGet("pack")]
    public async Task<IActionResult> Pack(CancellationToken cancellationToken)
    {
        using var pack = await maps.LoadAsync(cancellationToken);
        return pack is null ? NotFound() : Ok(pack.RootElement.Clone());
    }

    [HttpGet("zones")]
    public async Task<IActionResult> Zones(CancellationToken cancellationToken)
    {
        using var pack = await maps.LoadAsync(cancellationToken);
        if (pack is null)
            return NotFound();

        var active = await zones.LoadAsync(pack.RootElement, cancellationToken);
        return Ok(new
        {
            type = "FeatureCollection",
            features = active.Select(zone => new
            {
                type = "Feature",
                id = zone.Id,
                properties = new { zone.Kind, zone.ExpiresAt, zone.WindUnavailable, zone.Location, zone.ReportId, zone.Confirmed },
                geometry = new { type = "Polygon", coordinates = new[] { zone.Ring } }
            })
        });
    }

    [EnableRateLimiting("CorridorRoutes")]
    [HttpPost("route")]
    public async Task<IActionResult> Route(RouteRequest request, CancellationToken cancellationToken)
    {
        using var pack = await maps.LoadAsync(cancellationToken);
        if (pack is null || !routing.Configured)
            return StatusCode(503, new { message = "Silnik tras lub pakiet mapy nie jest skonfigurowany." });

        var current = new GeoPoint(request.Lat, request.Lon);
        if (!CorridorMapData.Contains(pack.RootElement, current))
            return BadRequest(new { message = "Punkt startu leży poza obszarem pakietu mapy." });

        CorridorPoi? destination = null;
        if (request.Destination is { } end)
        {
            var point = new GeoPoint(end.Lat, end.Lon);
            if (!CorridorMapData.Contains(pack.RootElement, point))
                return BadRequest(new { message = "Cel leży poza obszarem pakietu mapy." });
            if (point.DistanceTo(current) < 1)
                return BadRequest(new { message = "Wybierz dwa różne miejsca." });
            destination = new("destination", string.IsNullOrWhiteSpace(end.Name) ? "Wybrany cel" : end.Name.Trim(), "place", point);
        }

        var active = await zones.LoadAsync(pack.RootElement, cancellationToken);
        if (active.Any(zone => zone.WindUnavailable))
            return StatusCode(503, new { message = "Brak aktualnych danych o wietrze. Nie można sprawdzić trasy." });
        if (active.Any(zone => CorridorGeometry.Contains(current, zone.Ring)))
            return Conflict(new { message = "Punkt startu znajduje się w zgłoszonej strefie. Aplikacja nie może wskazać wyjścia poza nią." });
        if (destination is not null && active.Any(zone => CorridorGeometry.Contains(destination.Location, zone.Ring)))
            return Conflict(new { message = "Cel znajduje się w zgłoszonej strefie. Wybierz inne miejsce." });

        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(18));
            var route = await routing.FindAsync(current, active, pack.RootElement, deadline.Token, destination);
            if (route is null)
                return UnprocessableEntity(new { message = "Brak trasy spełniającej warunki omijania aktywnych stref." });

            return Ok(new
            {
                route.Destination,
                route.DistanceMeters,
                isDemo = maps.IsDemo,
                geometry = new { type = "LineString", coordinates = route.Shape.Select(point => point.Position) }
            });
        }
        catch (Exception error) when (error is HttpRequestException ||
                                      error is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return StatusCode(503, new { message = "Silnik tras jest chwilowo niedostępny." });
        }
    }

    public sealed record RouteRequest([Range(-90, 90)] double Lat, [Range(-180, 180)] double Lon,
        RouteDestination? Destination);

    public sealed record RouteDestination([Range(-90, 90)] double Lat, [Range(-180, 180)] double Lon,
        [StringLength(200)] string? Name);
    public sealed record PlaceRequest([Required, StringLength(200, MinimumLength = 2)] string Query);
}
