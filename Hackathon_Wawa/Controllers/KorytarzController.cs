using Hackathon_Wawa.Api.Services.Routing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Hackathon_Wawa.Api.Controllers;

// "Bezpieczny korytarz": trasa ewakuacji omijająca strefy zagrożeń.
// Klient wysyła start, kilka najbliższych bezpiecznych punktów i wielokąty stref;
// serwer pyta silnik routingu o każdy cel i zwraca trasę o najkrótszym czasie dojścia.
// Bez logowania – ewakuacja nie może zależeć od konta. Limit zapytań chroni silnik przed nadużyciem.
[ApiController]
[Route("api/korytarz")]
public class KorytarzController(IRoutingEngine silnik, ILogger<KorytarzController> log) : ControllerBase
{
    private const int MaksCelow = 3;
    private const int MaksWierzcholkow = 200;
    private const double PromienDociaganiaM = 150;

    [AllowAnonymous]
    [EnableRateLimiting("korytarz")]
    [HttpPost("trasa")]
    public async Task<IActionResult> Trasa(RouteRequest zapytanie, CancellationToken ct)
    {
        var strefy = (zapytanie.Omijaj ?? [])
            .Where(p => p.Count >= 3)
            .Select(p => (IReadOnlyList<GeoPoint>)p.Take(MaksWierzcholkow).ToList())
            .ToList();

        var cele = zapytanie.Cele.Take(MaksCelow).ToList();
        var zadania = cele.Select(cel => SprobujAsync(cel)).ToList();
        var wyniki = await Task.WhenAll(zadania);

        // MinBy na krotkach (struct) rzuca przy pustej sekwencji – wybieramy spośród samych tras (null, gdy brak)
        var najlepszy = wyniki.Select(w => w.Trasa).OfType<RouteResult>().MinBy(t => t.CzasS);
        if (najlepszy is not null) return Ok(najlepszy);

        return wyniki.All(w => w.SilnikNiedostepny)
            ? StatusCode(StatusCodes.Status502BadGateway, $"Silnik tras ({silnik.Nazwa}) jest niedostępny.")
            : NotFound("Nie znaleziono trasy omijającej strefy zagrożeń.");

        async Task<(RouteResult? Trasa, bool SilnikNiedostepny)> SprobujAsync(RouteTarget cel)
        {
            try
            {
                var trasa = await silnik.RouteAsync(zapytanie.Start, cel, strefy, zapytanie.Profil, ct);
                if (trasa is not null || strefy.Count == 0) return (trasa, false);

                // Start albo cel tuż przy strefie: silnik dociąga punkt do najbliższej drogi, a ta leży
                // w wykluczonym obszarze – wtedy nie ma żadnej trasy. Ponawiamy ze strefami przy starcie/celu
                // zwężonymi do rdzenia (albo pominiętymi, gdy się nie da); klient sprawdza gotową trasę
                // względem pełnych stref i ostrzega, jeśli którąś przecina.
                GeoPoint[] punkty = [zapytanie.Start, new GeoPoint(cel.Lat, cel.Lng)];
                var poprawione = new List<IReadOnlyList<GeoPoint>>(strefy.Count);
                int zmienione = 0;
                foreach (var s in strefy)
                {
                    if (punkty.All(p => ExclusionPlanner.OdlegloscOdStrefyM(p, s) > PromienDociaganiaM))
                    {
                        poprawione.Add(s);
                        continue;
                    }
                    zmienione++;
                    if (ExclusionPlanner.Zawez(s, punkty, PromienDociaganiaM) is { } rdzen) poprawione.Add(rdzen);
                }
                if (zmienione == 0) return (null, false);

                trasa = await silnik.RouteAsync(zapytanie.Start, cel, poprawione, zapytanie.Profil, ct);
                return (trasa is null ? null : trasa with { PominieteStrefy = trasa.PominieteStrefy + zmienione }, false);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException
                                           or KeyNotFoundException or InvalidOperationException && !ct.IsCancellationRequested)
            {
                // Brak połączenia albo nieoczekiwana odpowiedź silnika – klient przełączy się na trasę offline
                log.LogWarning(ex, "Silnik tras {Silnik} niedostępny", silnik.Nazwa);
                return (null, true);
            }
        }
    }
}
