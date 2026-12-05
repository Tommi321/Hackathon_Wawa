using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.JSInterop;
using Tarcza.Wspolne;
using Tarcza.Wspolne.Modele;

namespace Tarcza.Services;

// Prawdziwe dane z backendu kolegów (Web API w C# + Entity Framework + SQL).
// Włączasz w wwwroot/appsettings.json: "Dane": { "Tryb": "Api", "AdresApi": "https://localhost:XXXX/" }
// Adresy endpointów: Tarcza.Wspolne/KontraktApi.cs.
//
// Offline: listy zapisujemy w pamięci przeglądarki i pokazujemy ostatni znany stan z jego datą.
// Delta sync: pobieramy tylko zdarzenia zmienione od ostatniej synchronizacji (?zmienioneOd=…).
public class ApiDaneService(HttpClient http, PamiecLokalna pamiec, Tozsamosc tozsamosc, IJSRuntime js) : IDaneService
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

    public Task<List<ObiektKrytyczny>> PobierzObiektyAsync() =>
        PobierzListeAsync<ObiektKrytyczny>(KontraktApi.Obiekty, "tarcza-cache-obiekty");

    public Task<List<Uzytkownik>> PobierzUzytkownikowAsync() =>
        PobierzListeAsync<Uzytkownik>(KontraktApi.Uzytkownicy, "tarcza-cache-uzytkownicy");

    public async Task<List<Zgloszenie>> PobierzZgloszeniaAsync()
    {
        _zgloszenia ??= await pamiec.WczytajAsync<List<Zgloszenie>>(KluczZgloszen);
        DaneZ ??= await pamiec.WczytajAsync<DateTime?>(KluczDaty);
        try
        {
            Naglowki();
            // Delta: od najnowszej znanej zmiany (czas SERWERA, nie zegar telefonu)
            DateTime? od = _zgloszenia is { Count: > 0 } ? _zgloszenia.Max(z => z.DataAktualizacji).AddMinutes(-1) : null;
            var zmienione = await http.GetFromJsonAsync<List<Zgloszenie>>(KontraktApi.ZgloszeniaOd(od), Json) ?? new();

            var wszystkie = (_zgloszenia ?? new()).ToDictionary(z => z.Id);
            foreach (var z in zmienione) wszystkie[z.Id] = z;
            _zgloszenia = wszystkie.Values.ToList();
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
        if (w.Status is 401 or 403) throw new UnauthorizedAccessException(string.IsNullOrWhiteSpace(w.Tekst) ? "Brak uprawnień." : w.Tekst.Trim('"'));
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
        var odpowiedz = await http.SendAsync(zadanie);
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

        var tresc = await odpowiedz.Content.ReadAsStringAsync();
        switch (odpowiedz.StatusCode)
        {
            case HttpStatusCode.Conflict:
            case HttpStatusCode.BadRequest:
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(tresc) ? "Nie można wykonać tej akcji." : tresc.Trim('"'));
            case HttpStatusCode.Forbidden:
            case HttpStatusCode.Unauthorized:
                // np. 403 "Najpierw potwierdź tożsamość…" – pokazujemy tekst serwera, jeśli jest
                throw new UnauthorizedAccessException(string.IsNullOrWhiteSpace(tresc) ? "Brak uprawnień do tej akcji." : tresc.Trim('"'));
            default:
                odpowiedz.EnsureSuccessStatusCode();
                break;
        }
    }

    private class OdpowiedzJs
    {
        public int Status { get; set; }
        public string Tekst { get; set; } = "";
    }
}
