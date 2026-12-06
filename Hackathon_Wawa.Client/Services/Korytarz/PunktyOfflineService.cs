using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Tarcza.Wspolne.Modele;

namespace Tarcza.Services.Korytarz;

// Punkty krytyczne dostępne w 100% offline: schrony, studnie oligoceńskie, szpitale, apteki, punkty zbiórki.
//
// Skąd dane (wygrywa najnowsza paczka):
//   1. wwwroot/dane/poi-warszawa.json – paczka wbudowana w aplikację (service worker trzyma ją offline),
//      generuje ją skrypt tools/pobierz-poi.ps1 z OpenStreetMap,
//   2. kopia w pamięci telefonu (localStorage) – zapisana po ostatnim odświeżeniu,
//   3. "Odśwież z OpenStreetMap" – zapytanie do Overpass API (tylko online, na żądanie).
public sealed class PunktyOfflineService(PamiecLokalna pamiec, NavigationManager nav)
{
    private const string Klucz = "tarcza-korytarz-poi";
    private const string PlikWbudowany = "dane/poi-warszawa.json";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // Warszawa: płd, zach, płn, wsch (kolejność Overpass)
    private const string ObszarOverpass = "52.09,20.85,52.37,21.28";

    private static readonly string[] SerweryOverpass =
    [
        "https://overpass-api.de/api/interpreter",
        "https://overpass.kumi.systems/api/interpreter"
    ];

    private Task? inicjalizacja;

    public BazaPunktow Baza { get; private set; } = new();

    public bool Odswiezam { get; private set; }

    public string? Blad { get; private set; }

    public event Action? Zmiana;

    public Task InicjalizujAsync() => inicjalizacja ??= WczytajAsync();

    private async Task WczytajAsync()
    {
        var zapisana = await pamiec.WczytajAsync<BazaPunktow>(Klucz);
        BazaPunktow? wbudowana = null;
        try
        {
            using var http = new HttpClient { BaseAddress = new Uri(nav.BaseUri), Timeout = TimeSpan.FromSeconds(10) };
            wbudowana = await http.GetFromJsonAsync<BazaPunktow>(PlikWbudowany, Json);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException)
        {
            // Brak pliku (nie wygenerowano) albo brak sieci w trybie deweloperskim – zostaje kopia z telefonu
        }

        Baza = new[] { zapisana, wbudowana }
            .Where(b => b is { Punkty.Count: > 0 })
            .OrderByDescending(b => b!.Pobrano)
            .FirstOrDefault() ?? new BazaPunktow();
        Zmiana?.Invoke();
    }

    // Świeże dane z OpenStreetMap. Punkty spoza OSM (np. oficjalne schrony z PSP) zostają.
    public async Task<bool> OdswiezZOsmAsync()
    {
        if (Odswiezam) return false;
        Odswiezam = true;
        Blad = null;
        Zmiana?.Invoke();
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(90) };
            foreach (var serwer in SerweryOverpass)
            {
                try
                {
                    using var tresc = new FormUrlEncodedContent([new("data", ZapytanieOverpass)]);
                    using var odpowiedz = await http.PostAsync(serwer, tresc);
                    if (!odpowiedz.IsSuccessStatusCode) continue;
                    var tekst = await odpowiedz.Content.ReadAsStringAsync();
                    if (!tekst.StartsWith("@type", StringComparison.Ordinal)) continue;   // błąd Overpass jako HTML

                    var punkty = ParsujCsv(tekst);
                    if (punkty.Count == 0) continue;
                    punkty.AddRange(Baza.Punkty.Where(p => !ZOsm(p.Id)));
                    Baza = new BazaPunktow
                    {
                        Pobrano = DateTime.UtcNow,
                        Zrodlo = "OpenStreetMap (ODbL) przez Overpass API",
                        Obszar = [20.85, 52.09, 21.28, 52.37],
                        Punkty = punkty
                    };
                    await pamiec.ZapiszAsync(Klucz, Baza);
                    return true;
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
                {
                    // następny serwer
                }
            }
            Blad = "Serwery OpenStreetMap nie odpowiadają. Zostają dotychczasowe dane.";
            return false;
        }
        finally
        {
            Odswiezam = false;
            Zmiana?.Invoke();
        }
    }

    private static bool ZOsm(string id) => id.Length > 1 && id[0] is 'n' or 'w' or 'r' && char.IsDigit(id[1]);

    // To samo zapytanie co w tools/pobierz-poi.ps1
    private static readonly string ZapytanieOverpass = $$"""
        [out:csv(::type,::id,::lat,::lon,amenity,emergency,man_made,drinking_water,access,name,description,"addr:street","addr:housenumber",opening_hours;true;"\t")][timeout:120];
        (
          nwr["amenity"="hospital"]({{ObszarOverpass}});
          nwr["amenity"="pharmacy"]({{ObszarOverpass}});
          nwr["emergency"="assembly_point"]({{ObszarOverpass}});
          nwr["emergency"="shelter"]({{ObszarOverpass}});
          nwr["man_made"="water_well"]["name"~"oligoce",i]({{ObszarOverpass}});
          nwr["man_made"="water_well"]["description"~"oligoce",i]({{ObszarOverpass}});
          nwr["man_made"="water_well"]["drinking_water"="yes"]({{ObszarOverpass}});
          nwr["amenity"="drinking_water"]["name"~"oligoce",i]({{ObszarOverpass}});
        );
        out center;
        """;

    private static List<PunktBezpieczny> ParsujCsv(string tekst)
    {
        var wiersze = tekst.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var naglowek = wiersze[0].TrimEnd('\r').Split('\t');
        int Kolumna(string nazwa) => Array.IndexOf(naglowek, nazwa);
        int cTyp = Kolumna("@type"), cId = Kolumna("@id"), cLat = Kolumna("@lat"), cLon = Kolumna("@lon");
        int cAmenity = Kolumna("amenity"), cEmergency = Kolumna("emergency"), cManMade = Kolumna("man_made");
        int cAccess = Kolumna("access"), cNazwa = Kolumna("name"), cUlica = Kolumna("addr:street"),
            cNumer = Kolumna("addr:housenumber"), cGodziny = Kolumna("opening_hours");

        var wynik = new List<PunktBezpieczny>();
        var widziane = new HashSet<string>();
        foreach (var wiersz in wiersze.Skip(1))
        {
            var p = wiersz.TrimEnd('\r').Split('\t');
            string Pole(int i) => i >= 0 && i < p.Length ? p[i] : "";

            TypPunktu? typ = (Pole(cAmenity), Pole(cEmergency), Pole(cManMade)) switch
            {
                ("hospital", _, _) => TypPunktu.Szpital,
                ("pharmacy", _, _) => TypPunktu.Apteka,
                (_, "assembly_point", _) => TypPunktu.PunktZbiorki,
                (_, "shelter", _) => TypPunktu.Schron,
                (_, _, "water_well") or ("drinking_water", _, _) when Pole(cAccess) is not ("private" or "no") => TypPunktu.Studnia,
                _ => null
            };
            if (typ is null ||
                !double.TryParse(Pole(cLat), NumberStyles.Float, CultureInfo.InvariantCulture, out var lat) ||
                !double.TryParse(Pole(cLon), NumberStyles.Float, CultureInfo.InvariantCulture, out var lng))
                continue;

            var id = (Pole(cTyp) is { Length: > 0 } t ? t[..1] : "n") + Pole(cId);
            if (!widziane.Add(id)) continue;

            var adres = string.Join(' ', new[] { Pole(cUlica), Pole(cNumer) }.Where(s => s.Length > 0));
            wynik.Add(new PunktBezpieczny
            {
                Id = id,
                Typ = typ.Value,
                Nazwa = Pole(cNazwa) is { Length: > 0 } nazwa ? nazwa : NazwaDomyslna(typ.Value),
                Lat = Math.Round(lat, 6),
                Lng = Math.Round(lng, 6),
                Adres = adres.Length > 0 ? adres : null,
                Godziny = Pole(cGodziny) is { Length: > 0 } g ? g : null
            });
        }
        return wynik;
    }

    public static string NazwaDomyslna(TypPunktu typ) => typ switch
    {
        TypPunktu.Szpital => "Szpital",
        TypPunktu.Apteka => "Apteka",
        TypPunktu.PunktZbiorki => "Punkt zbiórki",
        TypPunktu.Schron => "Miejsce schronienia",
        _ => "Studnia oligoceńska"
    };
}
