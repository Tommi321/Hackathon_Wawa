using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tarcza.Wspolne.Modele;

namespace Tarcza.Services.Korytarz;

// Aktualny wiatr z Open-Meteo (bez klucza, CORS dozwolony): https://open-meteo.com
// Ostatni pomiar trzymamy w pamięci telefonu – offline strefy liczą się z niego,
// a gdy jest starszy niż 6 godzin, zakładamy brak danych (strefy zachowawcze).
public sealed class PogodaService(PamiecLokalna pamiec)
{
    private const string Klucz = "tarcza-korytarz-wiatr";
    private static readonly TimeSpan Swiezy = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan Waznosc = TimeSpan.FromHours(6);

    private readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(8) };
    private bool wczytano;

    // Ostatni znany pomiar (może być nieaktualny – patrz Aktualny)
    public Wiatr? Ostatni { get; private set; }

    // Pomiar, którego wolno użyć do kształtu stref
    public Wiatr? Aktualny => Ostatni is { } w && DateTime.UtcNow - w.PomiarUtc < Waznosc ? w : null;

    public string? Blad { get; private set; }

    public async Task<Wiatr?> PobierzAsync(PunktGeo gdzie, bool online, bool wymus = false)
    {
        if (!wczytano)
        {
            wczytano = true;
            Ostatni ??= await pamiec.WczytajAsync<Wiatr>(Klucz);
        }

        if (Ostatni is { } w && !wymus && DateTime.UtcNow - w.PobranoUtc < Swiezy) return Aktualny;
        if (!online) return Aktualny;

        try
        {
            var adres = string.Create(CultureInfo.InvariantCulture,
                $"https://api.open-meteo.com/v1/forecast?latitude={gdzie.Lat:0.###}&longitude={gdzie.Lng:0.###}&current=wind_speed_10m,wind_direction_10m,wind_gusts_10m&wind_speed_unit=ms&timezone=GMT");
            var odpowiedz = await http.GetFromJsonAsync<OdpowiedzOpenMeteo>(adres);
            if (odpowiedz?.Current is { } c && c.WindSpeed is { } predkosc && c.WindDirection is { } kierunek)
            {
                var pomiar = DateTime.TryParse(c.Time, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var t) ? t : DateTime.UtcNow;
                Ostatni = new Wiatr(predkosc, kierunek, c.WindGusts, pomiar, DateTime.UtcNow);
                Blad = null;
                await pamiec.ZapiszAsync(Klucz, Ostatni);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException)
        {
            Blad = "Nie udało się pobrać danych o wietrze.";
        }
        return Aktualny;
    }

    private sealed class OdpowiedzOpenMeteo
    {
        [JsonPropertyName("current")]
        public Biezace? Current { get; set; }
    }

    private sealed class Biezace
    {
        [JsonPropertyName("time")]
        public string? Time { get; set; }

        [JsonPropertyName("wind_speed_10m")]
        public double? WindSpeed { get; set; }

        [JsonPropertyName("wind_direction_10m")]
        public double? WindDirection { get; set; }

        [JsonPropertyName("wind_gusts_10m")]
        public double? WindGusts { get; set; }
    }
}
