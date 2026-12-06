using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.JSInterop;
using Tarcza.Services.Radar;
using Tarcza.Wspolne.Logika;
using Tarcza.Wspolne.Logika.Korytarz;
using Tarcza.Wspolne.Modele;

namespace Tarcza.Services.Korytarz;

// "Bezpieczny korytarz": strefy rażenia wokół zgłoszeń + trasa do najbliższego bezpiecznego punktu,
// która je omija. Przelicza się sama, gdy:
//   • na trasie pojawi się nowa strefa (nowe zgłoszenie, zmiana wiatru),
//   • punkt docelowy znajdzie się w strefie,
//   • zejdziesz z trasy (przy włączonym GPS),
//   • wróci internet, a trasa była przybliżona (offline).
//
// Trasa online: backend → Valhalla / OpenRouteService (omijanie wielokątów po sieci dróg).
// Trasa offline: lokalny graf omijania stref (TrasaOffline) – zawsze działa, także bez backendu.
public sealed class KorytarzService : IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly PunktGeo Warszawa = new(52.2297, 21.0122);
    private const double ProgZejsciaM = 60;
    private static readonly TimeSpan OdstepPrzeliczen = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan OkresOdswiezania = TimeSpan.FromSeconds(20);

    private readonly Ocenianie ocenianie;
    private readonly KolejkaOfflineService kolejka;
    private readonly AlertyService alerty;
    private readonly SesjaService sesja;
    private readonly PogodaService pogoda;
    private readonly PunktyOfflineService punkty;
    private readonly IJSRuntime js;
    private readonly RadarService radar;
    private readonly HttpClient? api;   // null = brak backendu (tryb Fake) – tylko trasy offline

    private Timer? zegar;
    private bool aktywny;
    private bool przetwarzam;
    private bool ponow;
    private bool ostatnioOnline;
    private PunktGeo? ostatniaPozycja;
    private DateTime ostatniePrzeliczenie = DateTime.MinValue;
    private HashSet<string> znaneStrefyTrasy = new();
    private string? podpisRadaru;

    public KorytarzService(Ocenianie ocenianie, KolejkaOfflineService kolejka, AlertyService alerty,
        PogodaService pogoda, PunktyOfflineService punkty, IJSRuntime js, IConfiguration konfiguracja, NavigationManager nawigacja,
        SesjaService sesja, RadarService radar)
    {
        this.ocenianie = ocenianie;
        this.kolejka = kolejka;
        this.alerty = alerty;
        this.sesja = sesja;
        this.pogoda = pogoda;
        this.punkty = punkty;
        this.js = js;
        this.radar = radar;

        var adres = konfiguracja["Korytarz:AdresApi"];
        if (string.IsNullOrWhiteSpace(adres) && konfiguracja["Dane:Tryb"] == "Api")
            adres = konfiguracja["Dane:AdresApi"] ?? nawigacja.BaseUri;
        if (!string.IsNullOrWhiteSpace(adres))
            api = new HttpClient { BaseAddress = new Uri(adres), Timeout = TimeSpan.FromSeconds(20) };

        ocenianie.Odswiezono += PoOdswiezeniuZgloszen;
        kolejka.Zmiana += PoZmianieKolejki;
        alerty.Zmiana += PoZmianiePozycji;
        radar.Zmiana += PoZmianieRadaru;
        sesja.Zmiana += PoZmianieKolejki;
    }

    private sealed record ZnalezioneMiejsce(string Id, string Name, PolozenieMiejsca Location);
    private sealed record PolozenieMiejsca(double Lat, double Lon);

    public async Task<List<PunktBezpieczny>> SzukajMiejscAsync(string query, CancellationToken token)
    {
        if (api is not null)
        {
            try
            {
                using var response = await api.PostAsJsonAsync("api/corridor/places", new { query }, Json, token);
                if (response.IsSuccessStatusCode &&
                    await response.Content.ReadFromJsonAsync<List<ZnalezioneMiejsce>>(Json, token) is { Count: > 0 } wyniki)
                {
                    return wyniki.Select(p => new PunktBezpieczny
                    {
                        Id = p.Id, Nazwa = p.Name, Lat = p.Location.Lat, Lng = p.Location.Lon
                    }).ToList();
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException ||
                                       ex is OperationCanceledException && !token.IsCancellationRequested)
            {
                // Lokalna baza punktów jest dostępna również bez połączenia.
            }
        }

        await punkty.InicjalizujAsync().WaitAsync(token);
        return punkty.Baza.Punkty
            .Where(p => p.Nazwa.Contains(query, StringComparison.CurrentCultureIgnoreCase))
            .Take(6).ToList();
    }

    public void UstawCel(PunktBezpieczny cel)
    {
        WybranyCel = cel;
        Trasa = null;
        Blad = null;
        Zmiana?.Invoke();
    }

    // ---------- Stan dla UI ----------

    public IReadOnlyList<StrefaRazenia> Strefy { get; private set; } = [];
    public IReadOnlyList<ZnacznikZgloszenia> Zgloszenia { get; private set; } = [];

    public sealed record ZnacznikZgloszenia(string Id, int? ZgloszenieId, string Nazwa, string Ikona, PunktGeo Polozenie,
        RodzajZagrozenia Rodzaj, bool Potwierdzona, string Opis, double? ZasiegM);

    public TrasaEwakuacji? Trasa { get; private set; }

    public PunktGeo? Start { get; private set; }

    public bool StartZGps { get; private set; }

    // Cel wybrany ręcznie na mapie (null = najbliższy z wybranych typów)
    public PunktBezpieczny? WybranyCel { get; private set; }

    public HashSet<TypPunktu> TypyCelu { get; } = [TypPunktu.PunktZbiorki, TypPunktu.Szpital, TypPunktu.Schron];

    public ProfilTrasy Profil { get; set; } = ProfilTrasy.Pieszo;

    public bool Wyznaczam { get; private set; }

    public string? Blad { get; private set; }

    // Informacja o jakości trasy (np. przybliżona, bo brak sieci)
    public string? Uwaga { get; private set; }

    // Ostatnie automatyczne przeliczenie trasy i jego powód
    public string? Przeliczono { get; private set; }

    public DateTime? PrzeliczonoUtc { get; private set; }

    public bool Online => kolejka.Online;

    public bool SerwerTras => api is not null;

    public Wiatr? Wiatr => pogoda.Aktualny;

    public Wiatr? OstatniWiatr => pogoda.Ostatni;

    public PunktGeo Srodek => Start ?? Warszawa;

    public event Action? Zmiana;

    // ---------- Cykl życia (strona /korytarz) ----------

    public async Task AktywujAsync()
    {
        aktywny = true;
        ostatnioOnline = kolejka.Online;
        await punkty.InicjalizujAsync();
        if (Start is null && alerty.Pozycja is { } p)
        {
            Start = new PunktGeo(p.Lat, p.Lng);
            StartZGps = true;
        }

        if (kolejka.Online || ocenianie.Ostatnie is null)
        {
            try { await ocenianie.PobierzWszystkieAsync(); }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { }
        }
        await PrzeliczBezpiecznieAsync();
        zegar ??= new Timer(_ => _ = TykniecieAsync(), null, OkresOdswiezania, OkresOdswiezania);
    }

    public void Dezaktywuj()
    {
        aktywny = false;
        zegar?.Dispose();
        zegar = null;
    }

    // ---------- Akcje ----------

    public void UstawStart(PunktGeo start, bool zGps)
    {
        if (!zGps && Start != start) Trasa = null;
        Start = start;
        StartZGps = zGps;
        Blad = null;
        Zmiana?.Invoke();
    }

    // Jednorazowy odczyt GPS (działa bez internetu). Do śledzenia na żywo służą alerty w pobliżu (AlertyService).
    public async Task<bool> UstawStartZGpsAsync()
    {
        if (alerty.Pozycja is { } p)
        {
            UstawStart(new PunktGeo(p.Lat, p.Lng), true);
            return true;
        }
        try
        {
            var odczyt = await js.InvokeAsync<OdczytGps?>("tarcza.pobierzLokalizacje");
            if (odczyt is null)
            {
                Blad = "Nie udało się odczytać lokalizacji. Zezwól na dostęp albo kliknij swoje miejsce na mapie.";
                Zmiana?.Invoke();
                return false;
            }
            UstawStart(new PunktGeo(odczyt.Lat, odczyt.Lng), true);
            return true;
        }
        catch (JSException)
        {
            Blad = "Ta przeglądarka nie udostępnia lokalizacji. Kliknij swoje miejsce na mapie.";
            Zmiana?.Invoke();
            return false;
        }
    }

    public void PrzelaczTyp(TypPunktu typ)
    {
        if (!TypyCelu.Remove(typ)) TypyCelu.Add(typ);
        Zmiana?.Invoke();
    }

    // Wyznacza trasę. cel = konkretny punkt (kliknięty na mapie), null = najbliższy z wybranych typów.
    public async Task WyznaczAsync(PunktBezpieczny? cel = null, string? powod = null)
    {
        if (Start is not { } start)
        {
            Blad = "Wskaż, skąd wyruszasz: użyj lokalizacji albo kliknij swoje miejsce na mapie.";
            Zmiana?.Invoke();
            return;
        }

        if (Wyznaczam) return;
        if ((cel ?? WybranyCel) is { } celTrasy &&
            Geo.OdlegloscM(start.Lat, start.Lng, celTrasy.Lat, celTrasy.Lng) < 10)
        {
            Blad = "Wybierz dwa różne miejsca.";
            Zmiana?.Invoke();
            return;
        }

        Wyznaczam = true;
        Blad = null;
        Uwaga = null;
        Zmiana?.Invoke();
        try
        {
            await punkty.InicjalizujAsync();
            if (cel is not null) WybranyCel = cel;

            var strefy = Strefy;
            var mapa = new MapaStref(start, strefy);
            var startowe = mapa.Zawierajace(start).ToList();
            List<PunktBezpieczny> kandydaci = WybranyCel is { } wybrany
                ? [wybrany]
                : WyborCelu.Najblizsze(start, punkty.Baza.Punkty, TypyCelu, mapa, 3).Select(x => x.Punkt).ToList();

            if (kandydaci.Count == 0)
            {
                Blad = punkty.Baza.Punkty.Count == 0
                    ? "Brak bazy punktów w telefonie. Połącz się z internetem i odśwież punkty."
                    : TypyCelu.Count == 0
                        ? "Zaznacz, dokąd chcesz dotrzeć (np. punkt zbiórki albo szpital)."
                        : "W pobliżu nie ma punktów wybranego typu poza strefami zagrożeń. Zaznacz więcej typów.";
                return;
            }

            TrasaEwakuacji? trasa = null;
            if (kolejka.Online && api is not null)
                trasa = await TrasaOnlineAsync(start, kandydaci, strefy, mapa, startowe);

            if (trasa is null)
            {
                trasa = TrasaOfflineDla(start, kandydaci, mapa);
                Uwaga ??= !kolejka.Online
                    ? "Brak internetu – kierunek marszu w linii prostej z ominięciem stref (bez sieci dróg)."
                    : api is null
                        ? "Bez serwera tras – kierunek marszu w linii prostej z ominięciem stref."
                        : null;
            }

            if (trasa is null)
            {
                Blad = "Nie udało się wyznaczyć trasy omijającej strefy. Wybierz inny cel.";
                return;
            }

            var idStartowych = startowe.Select(s => s.Id).ToHashSet();
            var przecinane = mapa.Przecinane(trasa.Punkty).Where(s => !idStartowych.Contains(s.Id)).ToList();
            Trasa = trasa with { PrzecinaStrefy = przecinane.Select(s => s.Nazwa).Distinct().ToList() };
            znaneStrefyTrasy = idStartowych.Concat(przecinane.Select(s => s.Id)).ToHashSet();
            ostatniePrzeliczenie = DateTime.UtcNow;
            if (powod is not null)
            {
                Przeliczono = powod;
                PrzeliczonoUtc = DateTime.UtcNow;
            }
        }
        finally
        {
            Wyznaczam = false;
            Zmiana?.Invoke();
        }
    }

    public void Zakoncz()
    {
        Trasa = null;
        WybranyCel = null;
        Przeliczono = null;
        Uwaga = null;
        Blad = null;
        znaneStrefyTrasy.Clear();
        Zmiana?.Invoke();
    }

    public void UsunWybranyCel()
    {
        WybranyCel = null;
        Zmiana?.Invoke();
    }

    public void ZamknijKomunikat()
    {
        Przeliczono = null;
        Zmiana?.Invoke();
    }

    public List<(PunktBezpieczny Punkt, double OdlegloscM)> Najblizsze(int ile) =>
        WyborCelu.Najblizsze(Srodek, punkty.Baza.Punkty, TypyCelu, new MapaStref(Srodek, Strefy), ile);

    // ---------- Trasy ----------

    private async Task<TrasaEwakuacji?> TrasaOnlineAsync(PunktGeo start, List<PunktBezpieczny> kandydaci,
        IReadOnlyList<StrefaRazenia> strefy, MapaStref mapa, List<StrefaRazenia> startowe)
    {
        // Strefy, w których stoisz albo leży wybrany cel, nie mogą być wykluczone – silnik nie znalazłby drogi
        var pomin = startowe.Select(s => s.Id)
            .Concat(kandydaci.SelectMany(k => mapa.Zawierajace(new PunktGeo(k.Lat, k.Lng))).Select(s => s.Id))
            .ToHashSet();
        var zapytanie = new ZapytanieTrasy
        {
            Start = start,
            Cele = kandydaci.Select(k => new CelTrasy(k.Id, k.Lat, k.Lng)).ToList(),
            Omijaj = strefy.Where(s => !pomin.Contains(s.Id)).Select(s => s.Obrys.ToList()).ToList(),
            Profil = Profil
        };

        try
        {
            using var odpowiedz = await api!.PostAsJsonAsync("api/korytarz/trasa", zapytanie, Json);
            if (odpowiedz.StatusCode == HttpStatusCode.NotFound)
            {
                Uwaga = "Silnik tras nie znalazł drogi omijającej wszystkie strefy – pokazuję kierunek przybliżony.";
                return null;
            }
            if (!odpowiedz.IsSuccessStatusCode)
            {
                Uwaga = "Serwer tras jest niedostępny – pokazuję kierunek przybliżony.";
                return null;
            }

            var wynik = await odpowiedz.Content.ReadFromJsonAsync<OdpowiedzTrasy>(Json);
            if (wynik is not { Punkty.Count: >= 2 }) return null;

            var cel = kandydaci.FirstOrDefault(k => k.Id == wynik.CelId) ?? kandydaci[0];
            var kroki = wynik.Kroki.Select(k => new KrokTrasy(k.Instrukcja, k.DystansM, new PunktGeo(k.Lat, k.Lng))).ToList();
            if (wynik.PominieteStrefy > 0)
                Uwaga = $"Silnik tras zawęził lub pominął strefy: {wynik.PominieteStrefy} (limit obszaru albo strefa tuż przy starcie lub celu) – trasa jest sprawdzana lokalnie.";
            return new TrasaEwakuacji(cel, start, wynik.Punkty, wynik.DystansM, wynik.CzasS, ZrodloTrasy.Online,
                wynik.Silnik, kroki, [], startowe.Count > 0, DateTime.UtcNow);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException)
        {
            Uwaga = "Brak połączenia z serwerem tras – kierunek marszu w linii prostej z ominięciem stref.";
            return null;
        }
    }

    private static TrasaEwakuacji? TrasaOfflineDla(PunktGeo start, List<PunktBezpieczny> kandydaci, MapaStref mapa)
    {
        TrasaOffline.Wynik? najlepszy = null;
        PunktBezpieczny? cel = null;
        foreach (var k in kandydaci)
        {
            var wynik = TrasaOffline.Wyznacz(start, new PunktGeo(k.Lat, k.Lng), mapa);
            if (wynik is not null && (najlepszy is null || wynik.DystansM < najlepszy.DystansM))
            {
                najlepszy = wynik;
                cel = k;
            }
        }
        if (najlepszy is null || cel is null) return null;

        return new TrasaEwakuacji(cel, start, najlepszy.Punkty, najlepszy.DystansM,
            najlepszy.DystansM / TrasaOffline.PredkoscPieszaMs, ZrodloTrasy.Offline, "Offline – graf omijania stref",
            KrokiOffline(najlepszy, cel), [], najlepszy.StrefyStartu.Count > 0, DateTime.UtcNow);
    }

    // Wskazówki "idź na północny wschód – 400 m"; odcinki o podobnym kierunku łączymy
    private static List<KrokTrasy> KrokiOffline(TrasaOffline.Wynik w, PunktBezpieczny cel)
    {
        var p = w.Punkty;
        var kroki = new List<KrokTrasy>();
        if (w.StrefyStartu.FirstOrDefault() is { } strefa)
        {
            kroki.Add(new KrokTrasy(strefa.ZaleznaOdWiatru
                ? $"Jesteś w strefie: {strefa.Nazwa}. Oddalaj się w poprzek wiatru (nie z wiatrem), osłoń usta i nos."
                : $"Jesteś w strefie: {strefa.Nazwa}. Opuść ją najkrótszą drogą.", 0, p[0]));
        }

        int i = 0;
        while (i < p.Count - 1)
        {
            double namiar = Geo.KierunekStopnie(p[i].Lat, p[i].Lng, p[i + 1].Lat, p[i + 1].Lng);
            double dystans = Geo.OdlegloscM(p[i].Lat, p[i].Lng, p[i + 1].Lat, p[i + 1].Lng);
            int j = i + 1;
            while (j < p.Count - 1)
            {
                double nastepny = Geo.KierunekStopnie(p[j].Lat, p[j].Lng, p[j + 1].Lat, p[j + 1].Lng);
                if (Geo.RoznicaKatow(nastepny, namiar) > 20) break;
                dystans += Geo.OdlegloscM(p[j].Lat, p[j].Lng, p[j + 1].Lat, p[j + 1].Lng);
                j++;
            }
            kroki.Add(new KrokTrasy($"Idź na {Kierunki.Pelny(namiar)} ({namiar:0}°) – {dystans.Metry()}", dystans, p[i]));
            i = j;
        }
        kroki.Add(new KrokTrasy($"Cel: {cel.Nazwa}", 0, p[^1]));
        return kroki;
    }

    // ---------- Strefy i automatyczne przeliczanie ----------

    private async Task PrzeliczStrefyAsync()
    {
        var kategorie = await ocenianie.KategorieAsync();
        var wiatr = aktywny ? await pogoda.PobierzAsync(Srodek, kolejka.Online) : pogoda.Aktualny;
        var strefy = new List<StrefaRazenia>();
        var znaczniki = new List<ZnacznikZgloszenia>();
        var teraz = DateTime.UtcNow;
        var zapisane = ocenianie.Ostatnie ?? [];

        foreach (var w in zapisane)
        {
            if (!w.Otwarte || w.Z.Status == StatusZgloszenia.Nieaktualne || w.Z.WygasaO <= teraz) continue;
            bool potwierdzona = w.Z.Status is StatusZgloszenia.Potwierdzone or StatusZgloszenia.Zweryfikowane;
            DodajZgloszenie($"z{w.Z.Id}", w.Z.Id, w.Kategoria, new PunktGeo(w.Z.Lat, w.Z.Lng),
                w.Ocena.PromienStrefyM, potwierdzona, oczekuje: false);
        }

        var zapisaneOperacje = zapisane.Select(w => w.Z.IdLokalne).ToHashSet();
        foreach (var op in kolejka.OczekujaceZgloszenia)
        {
            if (op.UzytkownikId != (sesja.Aktualny?.Id ?? 0) || op.Zgloszenie is not { } z ||
                zapisaneOperacje.Contains(z.IdLokalne) ||
                kategorie.FirstOrDefault(k => k.Id == z.KategoriaId) is not { } kategoria) continue;

            DodajZgloszenie($"l{op.Id:N}", null, kategoria, new PunktGeo(z.Lat, z.Lng),
                kategoria.PromienStrefyM, potwierdzona: false, oczekuje: true);
        }

        // Radar rozchodzenia się kryzysu: omijamy też obszar, do którego zjawisko dotrze w ciągu godziny
        strefy.AddRange(radar.StrefyDoOminiecia());

        Strefy = strefy;
        Zgloszenia = znaczniki;

        void DodajZgloszenie(string id, int? zgloszenieId, Kategoria kategoria, PunktGeo punkt, double promien,
            bool potwierdzona, bool oczekuje)
        {
            var strefa = kategoria.PunktPomocy ? null :
                StrefyRazenia.Wyznacz(id, zgloszenieId, kategoria, punkt, promien, potwierdzona, wiatr);
            string opis = strefa?.Opis ?? "Zgłoszenie informacyjne";
            if (oczekuje) opis += " · czeka na wysłanie";
            if (strefa is not null) strefy.Add(strefa with { Opis = opis });
            znaczniki.Add(new(id, zgloszenieId, kategoria.Nazwa, kategoria.Ikona, punkt,
                strefa?.Rodzaj ?? RodzajZagrozenia.Brak, potwierdzona, opis, strefa?.ZasiegM));
        }
    }

    private async Task SprawdzTraseAsync()
    {
        if (Trasa is not { } t || Wyznaczam || DateTime.UtcNow - ostatniePrzeliczenie < OdstepPrzeliczen) return;

        var tutaj = StartZGps && alerty.Pozycja is { } gps ? new PunktGeo(gps.Lat, gps.Lng) : t.Start;
        var mapa = new MapaStref(tutaj, Strefy);
        string? powod = null;

        if (mapa.WStrefie(new PunktGeo(t.Cel.Lat, t.Cel.Lng)))
        {
            powod = $"Punkt docelowy ({t.Cel.Nazwa}) znalazł się w strefie zagrożenia – wybrano inny cel.";
            WybranyCel = null;
        }
        else if (mapa.Przecinane(Geometria.ResztaTrasy(tutaj, t.Punkty)).FirstOrDefault(s => !znaneStrefyTrasy.Contains(s.Id)) is { } nowa)
        {
            powod = $"Nowe zagrożenie na trasie: {nowa.Nazwa} – trasa przeliczona.";
        }
        else if (StartZGps && alerty.Pozycja is not null && Geometria.OdTrasy(tutaj, t.Punkty).OdlegloscM > ProgZejsciaM)
        {
            powod = "Zejście z trasy – wyznaczono nową od Twojej pozycji.";
        }
        else if (t.Zrodlo == ZrodloTrasy.Offline && kolejka.Online && api is not null)
        {
            powod = "Wróciło połączenie – trasa po drogach zamiast kierunku przybliżonego.";
        }

        if (powod is null) return;
        if (StartZGps) Start = tutaj;
        await WyznaczAsync(null, powod);
    }

    private async Task PrzeliczBezpiecznieAsync()
    {
        if (przetwarzam)
        {
            ponow = true;
            return;
        }
        przetwarzam = true;
        try
        {
            do
            {
                ponow = false;
                await PrzeliczStrefyAsync();
                await SprawdzTraseAsync();
            } while (ponow);
        }
        catch (Exception ex)
        {
            // Praca w tle – błąd nie może wyłączyć nawigacji; trasa zostaje ostatnia znana
            Console.Error.WriteLine($"Korytarz: {ex}");
        }
        finally
        {
            przetwarzam = false;
            Zmiana?.Invoke();
        }
    }

    private async Task TykniecieAsync()
    {
        if (!aktywny && Trasa is null) return;
        try
        {
            // Odświeżenie zgłoszeń wywoła Ocenianie.Odswiezono → przeliczenie stref
            if (kolejka.Online) await ocenianie.PobierzWszystkieAsync();
            else await PrzeliczBezpiecznieAsync();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
        }
    }

    private void PoOdswiezeniuZgloszen()
    {
        if (aktywny || Trasa is not null) _ = PrzeliczBezpiecznieAsync();
    }

    private void PoZmianieKolejki()
    {
        bool online = kolejka.Online;
        bool zmianaPolaczenia = online != ostatnioOnline;
        ostatnioOnline = online;
        if (aktywny || Trasa is not null || zmianaPolaczenia) _ = PrzeliczBezpiecznieAsync();
    }

    // Nowa prognoza radaru (np. stożek przesunął się albo pojawiło się nowe zjawisko)
    private void PoZmianieRadaru()
    {
        var podpis = string.Join(';', radar.Zjawiska.Select(z => $"{z.Id}:{z.Najwiekszy.SrodekCzola.Lat:0.####}:{z.Najwiekszy.SrodekCzola.Lng:0.####}"));
        if (podpis == podpisRadaru) return;
        podpisRadaru = podpis;
        if (aktywny || Trasa is not null) _ = PrzeliczBezpiecznieAsync();
    }

    private void PoZmianiePozycji()
    {
        if (alerty.Pozycja is not { } p) return;
        var nowa = new PunktGeo(p.Lat, p.Lng);
        if (nowa == ostatniaPozycja) return;
        ostatniaPozycja = nowa;
        if (!StartZGps && Start is not null) return;   // start wskazany ręcznie – GPS go nie nadpisuje

        Start = nowa;
        StartZGps = true;
        if (Trasa is not null) _ = PrzeliczBezpiecznieAsync();
        else Zmiana?.Invoke();
    }

    public void Dispose()
    {
        zegar?.Dispose();
        api?.Dispose();
        ocenianie.Odswiezono -= PoOdswiezeniuZgloszen;
        kolejka.Zmiana -= PoZmianieKolejki;
        alerty.Zmiana -= PoZmianiePozycji;
        radar.Zmiana -= PoZmianieRadaru;
        sesja.Zmiana -= PoZmianieKolejki;
    }

    private sealed record OdczytGps(double Lat, double Lng, int? Dokladnosc);
}
