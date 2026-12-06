using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Hackathon_Wawa.Api.Services.Routing;

// OpenRouteService (https://openrouteservice.org/dev/#/api-docs/v2/directions):
// POST /v2/directions/{profil}/geojson z options.avoid_polygons (MultiPolygon).
// Limit ORS dotyczy pola i rozpiętości wielokątów (nie obwodu), więc nie przycinamy stref.
// Wymaga darmowego klucza: dotnet user-secrets set "Routing:OpenRouteService:ApiKey" "..."
public sealed class OpenRouteServiceRoutingEngine(HttpClient http, IOptions<RoutingOptions> opcje, ILogger<OpenRouteServiceRoutingEngine> log) : IRoutingEngine
{
    public string Nazwa => "OpenRouteService";

    public async Task<RouteResult?> RouteAsync(GeoPoint start, RouteTarget cel, IReadOnlyList<IReadOnlyList<GeoPoint>> omijaj,
        RouteProfile profil, CancellationToken ct)
    {
        var klucz = opcje.Value.OpenRouteService.ApiKey;
        if (string.IsNullOrWhiteSpace(klucz))
            throw new HttpRequestException("Brak klucza Routing:OpenRouteService:ApiKey.");

        var zapytanie = new Dictionary<string, object>
        {
            ["coordinates"] = new[] { new[] { start.Lng, start.Lat }, new[] { cel.Lng, cel.Lat } },
            ["language"] = "pl",
            ["instructions"] = true
        };
        if (omijaj.Count > 0)
        {
            zapytanie["options"] = new
            {
                avoid_polygons = new
                {
                    type = "MultiPolygon",
                    coordinates = omijaj.Select(p => new[] { p.Append(p[0]).Select(x => new[] { x.Lng, x.Lat }) })
                }
            };
        }

        var sciezka = profil == RouteProfile.Samochodem ? "v2/directions/driving-car/geojson" : "v2/directions/foot-walking/geojson";
        using var zadanie = new HttpRequestMessage(HttpMethod.Post, sciezka) { Content = JsonContent.Create(zapytanie) };
        zadanie.Headers.TryAddWithoutValidation("Authorization", klucz);
        using var odpowiedz = await http.SendAsync(zadanie, ct);
        var tekst = await odpowiedz.Content.ReadAsStringAsync(ct);
        if (odpowiedz.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound)
        {
            log.LogInformation("ORS: brak trasy do {Cel}: {Blad}", cel.Id, tekst.Length > 300 ? tekst[..300] : tekst);
            return null;
        }
        if (!odpowiedz.IsSuccessStatusCode)
            throw new HttpRequestException($"OpenRouteService odpowiedział {(int)odpowiedz.StatusCode}");

        using var json = JsonDocument.Parse(tekst);
        var cecha = json.RootElement.GetProperty("features")[0];
        var punkty = cecha.GetProperty("geometry").GetProperty("coordinates").EnumerateArray()
            .Select(p => new GeoPoint(p[1].GetDouble(), p[0].GetDouble())).ToList();
        if (punkty.Count < 2) return null;

        var wlasciwosci = cecha.GetProperty("properties");
        var kroki = new List<RouteStep>();
        foreach (var odcinek in wlasciwosci.GetProperty("segments").EnumerateArray())
        {
            foreach (var krok in odcinek.GetProperty("steps").EnumerateArray())
            {
                int indeks = Math.Clamp(krok.GetProperty("way_points")[0].GetInt32(), 0, punkty.Count - 1);
                kroki.Add(new RouteStep(krok.GetProperty("instruction").GetString() ?? "", krok.GetProperty("distance").GetDouble(),
                    punkty[indeks].Lat, punkty[indeks].Lng));
            }
        }

        var podsumowanie = wlasciwosci.GetProperty("summary");
        double dystans = podsumowanie.TryGetProperty("distance", out var d) ? d.GetDouble() : 0;
        double czas = podsumowanie.TryGetProperty("duration", out var t) ? t.GetDouble() : 0;
        return new RouteResult(cel.Id, punkty, dystans, czas, kroki, Nazwa, 0);
    }
}
