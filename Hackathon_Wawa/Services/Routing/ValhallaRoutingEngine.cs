using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Hackathon_Wawa.Api.Services.Routing;

// Valhalla (https://valhalla.github.io/valhalla/api/turn-by-turn/api-reference/):
// POST /route z "exclude_polygons" – drogi przecinające wielokąty są pomijane.
// Instrukcje po polsku (language: pl-PL). Kształt trasy: polyline z precyzją 6.
public sealed class ValhallaRoutingEngine(HttpClient http, IOptions<RoutingOptions> opcje, ILogger<ValhallaRoutingEngine> log) : IRoutingEngine
{
    public string Nazwa => "Valhalla";

    public async Task<RouteResult?> RouteAsync(GeoPoint start, RouteTarget cel, IReadOnlyList<IReadOnlyList<GeoPoint>> omijaj,
        RouteProfile profil, CancellationToken ct)
    {
        var plan = ExclusionPlanner.Zaplanuj(start, new GeoPoint(cel.Lat, cel.Lng), omijaj, opcje.Value.Valhalla.MaksObwodWykluczenM);
        var zapytanie = new Dictionary<string, object>
        {
            ["locations"] = new[] { new { lat = start.Lat, lon = start.Lng }, new { lat = cel.Lat, lon = cel.Lng } },
            ["costing"] = profil == RouteProfile.Samochodem ? "auto" : "pedestrian",
            ["directions_options"] = new { units = "kilometers", language = "pl-PL" }
        };
        zapytanie["costing_options"] = new Dictionary<string, object>
        {
            [(string)zapytanie["costing"]] = new { shortest = true }
        };
        if (plan.Pierscienie.Count > 0)
            zapytanie["exclude_polygons"] = plan.Pierscienie.Select(p => p.Select(x => new[] { x.Lng, x.Lat }));

        using var odpowiedz = await http.PostAsJsonAsync("route", zapytanie, ct);
        var tekst = await odpowiedz.Content.ReadAsStringAsync(ct);
        if (odpowiedz.StatusCode == HttpStatusCode.BadRequest)
        {
            // np. 442 "No path could be found for input" – nie ma drogi omijającej strefy
            log.LogInformation("Valhalla: brak trasy do {Cel}: {Blad}", cel.Id, tekst.Length > 300 ? tekst[..300] : tekst);
            return null;
        }
        if (!odpowiedz.IsSuccessStatusCode)
            throw new HttpRequestException($"Valhalla odpowiedziała {(int)odpowiedz.StatusCode}");

        using var json = JsonDocument.Parse(tekst);
        var trip = json.RootElement.GetProperty("trip");
        var noga = trip.GetProperty("legs")[0];
        var punkty = Polyline.Dekoduj(noga.GetProperty("shape").GetString() ?? "", 6);
        if (punkty.Count < 2) return null;

        var kroki = new List<RouteStep>();
        foreach (var manewr in noga.GetProperty("maneuvers").EnumerateArray())
        {
            int indeks = Math.Clamp(manewr.GetProperty("begin_shape_index").GetInt32(), 0, punkty.Count - 1);
            kroki.Add(new RouteStep(
                manewr.GetProperty("instruction").GetString() ?? "",
                manewr.GetProperty("length").GetDouble() * 1000,
                punkty[indeks].Lat, punkty[indeks].Lng));
        }

        var podsumowanie = trip.GetProperty("summary");
        return new RouteResult(cel.Id, punkty, podsumowanie.GetProperty("length").GetDouble() * 1000,
            podsumowanie.GetProperty("time").GetDouble(), kroki, Nazwa, plan.Pominiete);
    }
}

// Google Encoded Polyline (Valhalla używa precyzji 6, ORS w GeoJSON podaje współrzędne wprost)
public static class Polyline
{
    public static List<GeoPoint> Dekoduj(string zakodowany, int precyzja)
    {
        var punkty = new List<GeoPoint>();
        double mnoznik = Math.Pow(10, precyzja);
        int indeks = 0, lat = 0, lng = 0;
        while (indeks < zakodowany.Length)
        {
            lat += NastepnaWartosc(zakodowany, ref indeks);
            lng += NastepnaWartosc(zakodowany, ref indeks);
            punkty.Add(new GeoPoint(lat / mnoznik, lng / mnoznik));
        }
        return punkty;
    }

    private static int NastepnaWartosc(string s, ref int indeks)
    {
        int wynik = 0, przesuniecie = 0, b;
        do
        {
            b = s[indeks++] - 63;
            wynik |= (b & 0x1f) << przesuniecie;
            przesuniecie += 5;
        } while (b >= 0x20 && indeks < s.Length);
        return (wynik & 1) != 0 ? ~(wynik >> 1) : wynik >> 1;
    }
}
