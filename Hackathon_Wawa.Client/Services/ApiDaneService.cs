using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.JSInterop;
using Tarcza.Wspolne;
using Tarcza.Services.Korytarz;
using Tarcza.Wspolne.Modele;

namespace Tarcza.Services;

// Prawdziwe dane z backendu kolegów (Web API w C# + Entity Framework + SQL).
// Włączasz w wwwroot/appsettings.json: "Dane": { "Tryb": "Api", "AdresApi": "https://localhost:XXXX/" }
// Adresy endpointów: Tarcza.Wspolne/KontraktApi.cs.
//
// Offline: listy zapisujemy w pamięci przeglądarki i pokazujemy ostatni znany stan z jego datą.
// Delta sync: pobieramy tylko zdarzenia zmienione od ostatniej synchronizacji (?zmienioneOd=…).
public class ApiDaneService(HttpClient http, PamiecLokalna pamiec, Tozsamosc tozsamosc, IJSRuntime js, PunktyOfflineService punkty) : IDaneService
{
    private const string KluczZgloszen = "tarcza-cache-zgloszenia";
    private const string KluczDaty = "tarcza-cache-dane-z";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private List<Zgloszenie>? _zgloszenia;

    public DateTime? DaneZ { get; private set; }

    public bool BramkaSmsDemo => false;

    // Prawdziwe SMS-y wysyła backend – w trybie Api ta symulacja nie działa
    public event Action<IReadOnlyList<SmsWychodzacy>>? SmsWyslane { add { } remove { } }

    // ---------- Odczyt ----------

    public Task<List<Kategoria>> PobierzKategorieAsync() =>
        PobierzListeAsync<Kategoria>(KontraktApi.Kategorie, "tarcza-cache-kategorie");

    public async Task<List<ObiektKrytyczny>> PobierzObiektyAsync()
    {
        await punkty.InicjalizujAsync();
        return punkty.Baza.Punkty.Select((punkt, index) => new ObiektKrytyczny
        {
            Id = index + 1,
            Nazwa = punkt.Nazwa,
            Lat = punkt.Lat,
            Lng = punkt.Lng,
            Typ = punkt.Typ switch
            {
                TypPunktu.Szpital => TypObiektu.Szpital,
                TypPunktu.Schron => TypObiektu.Schron,
                TypPunktu.Studnia => TypObiektu.PunktWody,
                TypPunktu.Apteka => TypObiektu.Apteka,
                _ => TypObiektu.PunktZbiorki
            }
        }).ToList();
    }

    public Task<List<Uzytkownik>> PobierzUzytkownikowAsync() =>
        PobierzAktualnegoUzytkownikaAsync();

    private async Task<List<Uzytkownik>> PobierzAktualnegoUzytkownikaAsync()
    {
        await WczytajSesjeAsync();
        if (tozsamosc.Token is null)
            return new();

        try
        {
            Naglowki();
            using var odpowiedz = await http.GetAsync(KontraktApi.Uzytkownicy);
            if (odpowiedz.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
            {
                await WylogujAsync();
                return new();
            }

            odpowiedz.EnsureSuccessStatusCode();
            var lista = await odpowiedz.Content.ReadFromJsonAsync<List<Uzytkownik>>(Json) ?? new();
            if (zapamietanaSesja is { } sesja)
                await ZapiszSesjeAsync(sesja with { Uzytkownik = lista.FirstOrDefault() });
            return lista;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return zapamietanaSesja?.Uzytkownik is { } uzytkownik ? [uzytkownik] : [];
        }
    }

    public async Task<List<Zgloszenie>> PobierzZgloszeniaAsync()
    {
        _zgloszenia ??= await pamiec.WczytajAsync<List<Zgloszenie>>(KluczZgloszen);
        DaneZ ??= await pamiec.WczytajAsync<DateTime?>(KluczDaty);
        try
        {
            Naglowki();
            _zgloszenia = await http.GetFromJsonAsync<List<Zgloszenie>>(KontraktApi.Zgloszenia, Json) ?? new();
            DaneZ = DateTime.UtcNow;

            await pamiec.ZapiszAsync(KluczZgloszen, _zgloszenia);
            await pamiec.ZapiszAsync(KluczDaty, DaneZ);
        }
        catch (HttpRequestException)
        {
            // Offline – zostaje ostatni znany stan (strony pokazują jego datę)
        }
        return _zgloszenia ?? new();
    }

    public async Task<Zgloszenie?> PobierzZgloszenieAsync(int id)
    {
        try
        {
            Naglowki();
            var odpowiedz = await http.GetAsync(KontraktApi.Zgloszenie(id));
            if (odpowiedz.StatusCode == HttpStatusCode.NotFound) return null;
            odpowiedz.EnsureSuccessStatusCode();
            var z = await odpowiedz.Content.ReadFromJsonAsync<Zgloszenie>(Json);
            if (z is not null && _zgloszenia is not null)
            {
                _zgloszenia.RemoveAll(x => x.Id == id);
                _zgloszenia.Add(z);
            }
            return z;
        }
        catch (HttpRequestException)
        {
            var zapisane = _zgloszenia ?? await pamiec.WczytajAsync<List<Zgloszenie>>(KluczZgloszen);
            return zapisane?.FirstOrDefault(z => z.Id == id);
        }
    }

    // ---------- Zapis (brak połączenia rzuca HttpRequestException – kolejka spróbuje później) ----------

    public sealed record LimitGoscia(int Limit, int Pozostalo);

    public Task<LimitGoscia?> PobierzLimitGosciaAsync() =>
        http.GetFromJsonAsync<LimitGoscia>("api/zgloszenia/limit-goscia", Json);

    public Task<WynikWyslania> DodajZgloszenieAsync(NoweZgloszenie nowe) =>
        WyslijAsync<WynikWyslania>(HttpMethod.Post, KontraktApi.Zgloszenia, nowe);

    public Task<Zgloszenie> OcenAsync(int zgloszenieId, NowaOcena ocena) =>
        WyslijAsync<Zgloszenie>(HttpMethod.Post, KontraktApi.Oceny(zgloszenieId), ocena);

    public async Task ZglosNaduzycieAsync(int zgloszenieId, NoweNaduzycie naduzycie)
    {
        Naglowki();
        var odpowiedz = await http.PostAsJsonAsync(KontraktApi.Naduzycia(zgloszenieId), naduzycie, Json);
        await SprawdzAsync(odpowiedz);
    }

    public Task<Zgloszenie> ModerujAsync(int zgloszenieId, DecyzjaModeratora decyzja) =>
        WyslijAsync<Zgloszenie>(HttpMethod.Put, KontraktApi.ModeracjaZgloszenia(zgloszenieId), decyzja);

    // Plik leży w IndexedDB, więc wysyła go JavaScript (multipart/form-data, pole "plik")
    public async Task<Media> DodajMediaAsync(int zgloszenieId, Guid idLokalne, PlikLokalny plik)
    {
        var adres = new Uri(http.BaseAddress!, $"{KontraktApi.Media(zgloszenieId)}?idLokalne={idLokalne}").ToString();
        OdpowiedzJs w;
        try
        {
            w = await js.InvokeAsync<OdpowiedzJs>("tarcza.media.wyslij", plik.Klucz, adres, NaglowkiSlownik());
        }
        catch (JSException)
        {
            // Nie da się odczytać pliku z IndexedDB (np. wyczyszczona pamięć) – ponawianie nic nie da
            throw new InvalidOperationException("Nie udało się odczytać pliku z pamięci telefonu.");
        }
        if (w.Status == 0) throw new HttpRequestException("Brak połączenia");
        if (w.Status is 400 or 409 or 410 or 413 or 415) throw new InvalidOperationException(string.IsNullOrWhiteSpace(w.Tekst) ? "Serwer odrzucił plik." : w.Tekst.Trim('"'));
        if (w.Status == 401) throw new SesjaWygaslaException();
        if (w.Status == 403) throw new UnauthorizedAccessException(string.IsNullOrWhiteSpace(w.Tekst) ? "Brak uprawnień." : w.Tekst.Trim('"'));
        if (w.Status >= 300) throw new HttpRequestException($"Błąd serwera {w.Status}");
        return JsonSerializer.Deserialize<Media>(w.Tekst, Json)!;
    }

    public async Task<PanelModeracji> PobierzModeracjeAsync()
    {
        Naglowki();
        var odpowiedz = await http.GetAsync(KontraktApi.Moderacja);
        await SprawdzAsync(odpowiedz);
        return (await odpowiedz.Content.ReadFromJsonAsync<PanelModeracji>(Json))!;
    }

    private const string KluczSesji = "tarcza-sesja";
    private bool sesjaWczytana;
    private TokenApi? zapamietanaSesja;

    public async Task<string?> UwierzytelnijAsync(string email, string password, string? username)
    {
        var adres = username is null ? "api/auth/login" : "api/auth/register";
        using var odpowiedz = await http.PostAsJsonAsync(adres, new { email, password, username }, Json);
        await SprawdzAsync(odpowiedz);
        var sesja = await OdczytajTokenAsync(odpowiedz);
        await ZapiszSesjeAsync(sesja);
        return sesja.Message;
    }

    public async Task WylogujAsync()
    {
        sesjaWczytana = true;
        zapamietanaSesja = null;
        tozsamosc.Token = null;
        tozsamosc.Uzytkownik = null;
        http.DefaultRequestHeaders.Authorization = null;
        try
        {
            await js.InvokeVoidAsync("sessionStorage.removeItem", KluczSesji);
        }
        catch (JSException)
        {
        }
    }

    private async Task WczytajSesjeAsync()
    {
        if (sesjaWczytana)
            return;

        sesjaWczytana = true;
        try
        {
            var json = await js.InvokeAsync<string?>("sessionStorage.getItem", KluczSesji);
            if (json is null)
                return;

            var sesja = JsonSerializer.Deserialize<TokenApi>(json, Json);
            if (sesja is not null && sesja.ExpiresAt > DateTimeOffset.UtcNow)
            {
                zapamietanaSesja = sesja;
                tozsamosc.Token = sesja.Token;
            }
            else
                await WylogujAsync();
        }
        catch (Exception ex) when (ex is JSException or JsonException)
        {
        }
    }

    private async Task ZapiszSesjeAsync(TokenApi sesja)
    {
        sesjaWczytana = true;
        zapamietanaSesja = sesja;
        tozsamosc.Token = sesja.Token;
        try
        {
            await js.InvokeVoidAsync("sessionStorage.setItem", KluczSesji, JsonSerializer.Serialize(sesja, Json));
        }
        catch (JSException)
        {
        }
    }

    private static async Task<TokenApi> OdczytajTokenAsync(HttpResponseMessage odpowiedz)
    {
        var sesja = await odpowiedz.Content.ReadFromJsonAsync<TokenApi>(Json);
        return sesja is { Token.Length: > 0 }
            ? sesja
            : throw new InvalidOperationException("Serwer nie zwrócił sesji logowania.");
    }

    private sealed record TokenApi(string Token, DateTimeOffset ExpiresAt, string? Message, Uzytkownik? Uzytkownik = null);

    // ---------- Konto ----------

    public async Task<KontoUzytkownika> PobierzKontoAsync()
    {
        Naglowki();
        return await http.GetFromJsonAsync<KontoUzytkownika>(KontraktApi.Konto, Json) ?? new KontoUzytkownika();
    }

    public async Task<string?> WyslijKodSmsAsync(string telefon)
    {
        Naglowki();
        var odpowiedz = await http.PostAsJsonAsync(KontraktApi.KontoTelefon, new ProsbaOKod { Telefon = telefon }, Json);
        await SprawdzAsync(odpowiedz);
        return null;   // kod przychodzi SMS-em
    }

    public Task<KontoUzytkownika> PotwierdzKodSmsAsync(string kod) =>
        WyslijAsync<KontoUzytkownika>(HttpMethod.Post, KontraktApi.KontoTelefonPotwierdz, new PotwierdzenieKodu { Kod = kod });

    public Task<KontoUzytkownika> ZapiszAlertyAsync(UstawieniaAlertow ustawienia) =>
        WyslijAsync<KontoUzytkownika>(HttpMethod.Put, KontraktApi.KontoAlerty, ustawienia);

    // Backend zwraca adres login.gov.pl – strona przekierowuje tam użytkownika, a po powrocie odświeża konto
    public Task<WynikWeryfikacji> PotwierdzTozsamoscAsync(MetodaWeryfikacji metoda) =>
        WyslijAsync<WynikWeryfikacji>(HttpMethod.Post, KontraktApi.KontoTozsamosc, new ProsbaOWeryfikacje { Metoda = metoda });

    public Task<WynikWyslania> OdbierzSmsDemoAsync(string tresc) =>
        throw new InvalidOperationException("W trybie Api SMS odbiera prawdziwa bramka (webhook api/sms/przychodzace).");

    // ---------- Pomocnicze ----------

    // Tymczasowo: kto pyta, w nagłówku (demo). Docelowo token JWT z logowania SMS – backend NIE ufa temu nagłówkowi.
    private void Naglowki()
    {
        http.DefaultRequestHeaders.Remove("X-Demo-Uzytkownik");
        if (tozsamosc.Id is { } id) http.DefaultRequestHeaders.Add("X-Demo-Uzytkownik", id.ToString());
        http.DefaultRequestHeaders.Authorization = tozsamosc.Token is null
            ? null
            : new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", tozsamosc.Token);
    }

    private Dictionary<string, string> NaglowkiSlownik()
    {
        var n = new Dictionary<string, string>();
        if (tozsamosc.Id is { } id) n["X-Demo-Uzytkownik"] = id.ToString();
        if (tozsamosc.Token is { } t) n["Authorization"] = $"Bearer {t}";
        return n;
    }

    private async Task<T> WyslijAsync<T>(HttpMethod metoda, string adres, object tresc)
    {
        Naglowki();
        using var zadanie = new HttpRequestMessage(metoda, adres) { Content = JsonContent.Create(tresc, options: Json) };
        using var odpowiedz = await http.SendAsync(zadanie);
        await SprawdzAsync(odpowiedz);
        return (await odpowiedz.Content.ReadFromJsonAsync<T>(Json))!;
    }

    private async Task<List<T>> PobierzListeAsync<T>(string adres, string kluczCache)
    {
        try
        {
            Naglowki();
            var lista = await http.GetFromJsonAsync<List<T>>(adres, Json) ?? new List<T>();
            await pamiec.ZapiszAsync(kluczCache, lista);
            return lista;
        }
        catch (HttpRequestException)
        {
            return await pamiec.WczytajAsync<List<T>>(kluczCache) ?? new List<T>();
        }
    }

    // 409 / 400 -> komunikat dla użytkownika, 401 / 403 -> brak uprawnień (z tekstem serwera), reszta -> błąd HTTP
    private static async Task SprawdzAsync(HttpResponseMessage odpowiedz)
    {
        if (odpowiedz.IsSuccessStatusCode) return;

        var tresc = await OdczytajKomunikatAsync(odpowiedz);
        switch (odpowiedz.StatusCode)
        {
            case HttpStatusCode.Conflict:
            case HttpStatusCode.BadRequest:
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(tresc) ? "Nie można wykonać tej akcji." : tresc.Trim('"'));
            case HttpStatusCode.Unauthorized:
                if (!string.IsNullOrWhiteSpace(tresc)) throw new UnauthorizedAccessException(tresc.Trim('"'));
                throw new SesjaWygaslaException();
            case HttpStatusCode.Forbidden:
                // np. 403 "Najpierw potwierdź tożsamość…" – pokazujemy tekst serwera, jeśli jest
                throw new UnauthorizedAccessException(string.IsNullOrWhiteSpace(tresc) ? "Brak uprawnień do tej akcji." : tresc.Trim('"'));
            default:
                odpowiedz.EnsureSuccessStatusCode();
                break;
        }
    }

    private static async Task<string> OdczytajKomunikatAsync(HttpResponseMessage odpowiedz)
    {
        var tekst = await odpowiedz.Content.ReadAsStringAsync();
        if (odpowiedz.Content.Headers.ContentType?.MediaType?.EndsWith("json", StringComparison.OrdinalIgnoreCase) != true)
            return odpowiedz.Content.Headers.ContentType?.MediaType == "text/plain" ? tekst : "";

        try
        {
            using var json = JsonDocument.Parse(tekst);
            var dane = json.RootElement;
            if (dane.ValueKind == JsonValueKind.String)
                return dane.GetString() ?? "";
            if (dane.ValueKind != JsonValueKind.Object)
                return "";
            if (dane.TryGetProperty("message", out var komunikat) && komunikat.ValueKind == JsonValueKind.String)
                return komunikat.GetString() ?? "";
            if (dane.TryGetProperty("errors", out var bledy) && bledy.ValueKind == JsonValueKind.Object)
                return string.Join(" ", bledy.EnumerateObject()
                    .Where(pole => pole.Value.ValueKind == JsonValueKind.Array)
                    .SelectMany(pole => pole.Value.EnumerateArray())
                    .Where(blad => blad.ValueKind == JsonValueKind.String)
                    .Select(blad => blad.GetString()));
        }
        catch (JsonException)
        {
        }

        return "";
    }

    public sealed class SesjaWygaslaException()
        : UnauthorizedAccessException("Sesja wygasła. Zaloguj się ponownie, aby zsynchronizować zapisane operacje.");

    private class OdpowiedzJs
    {
        public int Status { get; set; }
        public string Tekst { get; set; } = "";
    }
}
