using Hackathon_Wawa.Api.Services;
using Hackathon_Wawa.Shared.Radar;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hackathon_Wawa.Api.Controllers;

// Radar rozchodzenia się kryzysu po stronie serwera: ten sam silnik co w aplikacji (Hackathon_Wawa.Shared.Radar),
// liczony na aktywnych zgłoszeniach z bazy. Podstawa pod alerty SMS dla osób w stożku (KontoAlerty).
// Bez wywołań zewnętrznych: wiatr podaje klient (np. z Open-Meteo) albo bierzemy wartość domyślną.
[ApiController]
[Route("api/radar")]
public class RadarController(IReportService reports) : ControllerBase
{
    private static readonly SilnikPropagacji Silnik = new();
    private static readonly IModelTerenu Teren = new ModelTerenuWarszawy();

    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] double? wiatrZ, [FromQuery] double? wiatrMs)
    {
        var typy = (await reports.GetCategoriesAsync())
            .ToDictionary(k => k.Id, k => TypZjawiskaRozszerzenia.ZRodzaju(k.HazardKind));
        var odczyty = (await reports.GetActiveReportsAsync())
            .Where(r => typy.GetValueOrDefault(r.CategoryId) is not null)
            .Select(r => new Odczyt($"z{r.Id}", typy[r.CategoryId]!.Value, new GeoPunkt(r.Latitude, r.Longitude),
                DateTime.SpecifyKind(r.CreatedAt, DateTimeKind.Utc)))
            .ToList();

        var wiatr = wiatrZ is { } kierunek && wiatrMs is { } predkosc && predkosc is >= 0 and <= 60
            ? new WiatrRadaru(((kierunek % 360) + 360) % 360, predkosc, Domyslny: false)
            : Silnik.Ustawienia.WiatrDomyslny;
        var teraz = DateTime.UtcNow;
        var zjawiska = Silnik.Wyznacz(odczyty, new ModelSrodowiska(wiatr, Teren), teraz);

        return Ok(new
        {
            wyznaczono = teraz,
            wiatr,
            zjawiska = zjawiska.Select(z => new
            {
                z.Id,
                Typ = z.Typ.ToString(),
                Nazwa = z.Typ.Nazwa(),
                z.Pozycja,
                z.Azymut,
                z.PredkoscMs,
                z.Pewnosc,
                z.Uzasadnienie,
                Odczyty = z.Odczyty.Select(o => new { o.Id, o.Miejsce, o.CzasUtc }),
                Stozki = z.Stozki.Select(s => new { s.Minuty, s.PolKat, s.Obrys })
            })
        });
    }
}
