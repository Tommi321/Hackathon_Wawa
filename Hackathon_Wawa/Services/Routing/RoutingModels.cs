using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Hackathon_Wawa.Api.Services.Routing;

// Kontrakt POST api/korytarz/trasa (klient: Tarcza.Wspolne.Modele.ZapytanieTrasy / OdpowiedzTrasy)

public sealed record GeoPoint([Range(-90, 90)] double Lat, [Range(-180, 180)] double Lng);

public sealed record RouteTarget([Required, StringLength(64)] string Id, [Range(-90, 90)] double Lat, [Range(-180, 180)] double Lng);

[JsonConverter(typeof(JsonStringEnumConverter<RouteProfile>))]
public enum RouteProfile
{
    Pieszo,
    Samochodem
}

public sealed record RouteRequest(
    [Required] GeoPoint Start,
    [Required, MinLength(1), MaxLength(5)] List<RouteTarget> Cele,
    [MaxLength(60)] List<List<GeoPoint>>? Omijaj,
    RouteProfile Profil = RouteProfile.Pieszo);

public sealed record RouteStep(string Instrukcja, double DystansM, double Lat, double Lng);

public sealed record RouteResult(
    string CelId,
    IReadOnlyList<GeoPoint> Punkty,
    double DystansM,
    double CzasS,
    IReadOnlyList<RouteStep> Kroki,
    string Silnik,
    int PominieteStrefy);

// Silnik routingu, który umie ominąć wielokąty (Valhalla: exclude_polygons, ORS: avoid_polygons).
// null = brak trasy omijającej strefy; HttpRequestException = silnik niedostępny.
public interface IRoutingEngine
{
    string Nazwa { get; }

    Task<RouteResult?> RouteAsync(GeoPoint start, RouteTarget cel, IReadOnlyList<IReadOnlyList<GeoPoint>> omijaj,
        RouteProfile profil, CancellationToken ct);
}

public sealed class RoutingOptions
{
    // "Valhalla" (domyślnie, bez klucza) albo "OpenRouteService" (wymaga ApiKey)
    public string Silnik { get; set; } = "Valhalla";

    public ValhallaOptions Valhalla { get; set; } = new();

    public OpenRouteServiceOptions OpenRouteService { get; set; } = new();
}

public sealed class ValhallaOptions
{
    // Publiczna instancja FOSSGIS – do demo; produkcyjnie własna instancja Valhalla (Docker)
    public string Url { get; set; } = "https://valhalla1.openstreetmap.de/";

    // Limit sumy obwodów exclude_polygons na serwerze (publiczna instancja: 10 000 m)
    public double MaksObwodWykluczenM { get; set; } = 9500;
}

public sealed class OpenRouteServiceOptions
{
    public string Url { get; set; } = "https://api.openrouteservice.org/";

    // Klucz: dotnet user-secrets set "Routing:OpenRouteService:ApiKey" "..."
    public string? ApiKey { get; set; }
}
