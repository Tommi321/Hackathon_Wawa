using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using Tarcza.Wspolne.Logika;
using Tarcza.Wspolne.Modele;

namespace Tarcza.Services;

public record ObserwowaneMiejsce(string Nazwa, double Lat, double Lng, int PromienM);
public record FiltryAlertow(bool Gps, int? PromienGpsM, int[]? Kategorie, ObserwowaneMiejsce[] Miejsca);

public record Pozycja(double Lat, double Lng, double? DokladnoscM, double? Kierunek, bool Symulowana);

public record AlertBliskosci(int ZgloszenieId, string Tytul, string Tresc, PoziomPriorytetu Poziom,
    StatusZgloszenia Status, double OdlegloscM, bool WStrefie, int Inne);

// ALERTY ZBLIŻENIOWE "jak w aplikacji mapowej" (rozdz. 2 specyfikacji).
// Lokalizacja zostaje w telefonie – liczymy wszystko lokalnie, na zapisanych strefach,
// więc działa też bez internetu (GPS nie potrzebuje sieci).
// Wyzwalanie: odległość od krawędzi strefy (zależna od poziomu), kierunek ruchu (jeśli znany),
// status i aktualność. Bez powtórzeń – ponownie tylko przy istotnej zmianie.
public class AlertyService(IJSRuntime js, Ocenianie ocenianie, PamiecLokalna pamiec, KolejkaOfflineService kolejka, NavigationManager nav) : IDisposable
{
    private const string KluczFiltrow = "tarcza-filtry-alertow";
    public FiltryAlertow Filtry { get; private set; } = new(true, null, null, []);

    public async Task ZapiszFiltryAsync(FiltryAlertow filtry)
    {
        await pamiec.ZapiszAsync(KluczFiltrow, filtry);
        Filtry = filtry;
        await PobierzZdarzeniaAsync(pominOdswiezanieMapy: false);
        await SprawdzAsync();
    }

    private const string KluczHistorii = "tarcza-alerty-v2";

    private record Wpis(PoziomPriorytetu Poziom, StatusZgloszenia Status, bool WStrefie);

    private Dictionary<int, Wpis> _historia = new();
    private DotNetObjectReference<AlertyService>? _uchwyt;
    private Task? _inicjalizacja;
    private Timer? _spacer;
    private Timer? _odswiezanie;
    private bool _pobieranie;
    private (double Lat, double Lng)? _poprzednia;

    public Pozycja? Pozycja { get; private set; }

    public bool GpsWlaczony { get; private set; }

    public string? BladGps { get; private set; }

    public bool SpacerTrwa => _spacer is not null;

    public AlertBliskosci? Aktualny { get; private set; }

    public event Action? Zmiana;

    // Od jakiej odległości od krawędzi strefy ostrzegamy
    public static int ProgM(PoziomPriorytetu p) => p switch
    {
        PoziomPriorytetu.Krytyczne => 500,
        PoziomPriorytetu.Pilne => 300,
        PoziomPriorytetu.Wazne => 150,
        _ => 0   // P4 tylko gdy wejdziesz w strefę
    };

    public Task InicjalizujAsync() => _inicjalizacja ??= WczytajAsync();

    private async Task WczytajAsync()
    {
        _historia = await pamiec.WczytajAsync<Dictionary<int, Wpis>>(KluczHistorii) ?? new();
        Filtry = await pamiec.WczytajAsync<FiltryAlertow>(KluczFiltrow) ?? Filtry;
        ocenianie.Odswiezono += PoOdswiezeniu;
        var odstep = TimeSpan.FromSeconds(30);
        _odswiezanie = new Timer(_ => _ = PobierzZdarzeniaAsync(), null, TimeSpan.Zero, odstep);
    }

    // ---------- GPS ----------

    public async Task<bool> WlaczGpsAsync()
    {
        _uchwyt ??= DotNetObjectReference.Create(this);
        try
        {
            GpsWlaczony = await js.InvokeAsync<bool>("tarcza.gps.start", _uchwyt);
            BladGps = GpsWlaczony ? null : "Ta przeglądarka nie udostępnia lokalizacji.";
        }
        catch (JSException)
        {
            GpsWlaczony = false;
            BladGps = "Nie udało się włączyć lokalizacji.";
        }
        Zmiana?.Invoke();
        return GpsWlaczony;
    }

    public async Task WylaczGpsAsync()
    {
        try { await js.InvokeVoidAsync("tarcza.gps.stop"); } catch (JSException) { }
        GpsWlaczony = false;
        if (!SpacerTrwa) Pozycja = null;
        Zmiana?.Invoke();
    }

    [JSInvokable]
    public Task UstawPozycje(double lat, double lng, double? dokladnosc, double? kierunek)
    {
        if (SpacerTrwa) return Task.CompletedTask;   // w trakcie symulacji ignorujemy prawdziwy GPS
        return UstawAsync(lat, lng, dokladnosc, kierunek, symulowana: false);
    }

    [JSInvokable]
    public void BladLokalizacji(int kod)
    {
        BladGps = kod == 1
            ? "Brak zgody na lokalizację. Włącz ją w ustawieniach przeglądarki (wymaga https albo localhost)."
            : "Nie udało się ustalić lokalizacji.";
        Zmiana?.Invoke();
    }

    private async Task UstawAsync(double lat, double lng, double? dokladnosc, double? kierunek, bool symulowana)
    {
        // Kierunek ruchu z dwóch kolejnych pozycji, gdy telefon go nie podaje
        if (kierunek is null && _poprzednia is { } p && Geo.OdlegloscM(p.Lat, p.Lng, lat, lng) > 15)
            kierunek = Geo.KierunekStopnie(p.Lat, p.Lng, lat, lng);
        if (kierunek is null && Pozycja?.Kierunek is { } stary) kierunek = stary;
        if (_poprzednia is null || Geo.OdlegloscM(_poprzednia.Value.Lat, _poprzednia.Value.Lng, lat, lng) > 15)
            _poprzednia = (lat, lng);

        Pozycja = new Pozycja(lat, lng, dokladnosc, kierunek, symulowana);
        BladGps = null;
        Zmiana?.Invoke();
        await SprawdzAsync();
    }

    // ---------- Demo: spacer w stronę zagrożenia ----------

    public void SymulujSpacer()
    {
        ZatrzymajSpacer();
        var cel = (ocenianie.Ostatnie ?? new())
            .Where(w => w.Otwarte && !w.PunktPomocy && !w.Kategoria.Wrazliwa && w.Ocena.Poziom <= PoziomPriorytetu.Pilne)
            .OrderBy(w => w.Ocena.Ostrzezenie == RodzajOstrzezenia.MocneOstrzezenie ? 0 : 1)
            .ThenBy(w => w.Ocena.Poziom)
            .ThenByDescending(w => w.Ocena.Pewnosc)
            .FirstOrDefault();
        if (cel is null) return;

        // Start ok. 900 m przed krawędzią strefy, idziemy prosto na nią
        double kierunekStartu = 200;
        var start = Geo.Przesun(cel.Z.Lat, cel.Z.Lng, kierunekStartu, cel.Ocena.PromienStrefyM + 900);
        double kierunekMarszu = Geo.KierunekStopnie(start.Lat, start.Lng, cel.Z.Lat, cel.Z.Lng);
        var pozycja = start;
        int krok = 0;
        _poprzednia = null;

        _spacer = new Timer(_ =>
        {
            krok++;
            double doCelu = Geo.OdlegloscM(pozycja.Lat, pozycja.Lng, cel.Z.Lat, cel.Z.Lng);
            if (krok > 40 || doCelu < cel.Ocena.PromienStrefyM * 0.6)
            {
                _spacer?.Dispose();
                _spacer = null;
                Zmiana?.Invoke();
                return;
            }
            pozycja = Geo.Przesun(pozycja.Lat, pozycja.Lng, kierunekMarszu, 60);
            _ = UstawAsync(pozycja.Lat, pozycja.Lng, 10, kierunekMarszu, symulowana: true);
        }, null, TimeSpan.Zero, TimeSpan.FromMilliseconds(900));
        Zmiana?.Invoke();
    }

    public void ZatrzymajSpacer()
    {
        _spacer?.Dispose();
        _spacer = null;
        Zmiana?.Invoke();
    }

    // ---------- Wyzwalanie alertów ----------

    public void Odrzuc()
    {
        Aktualny = null;
        Zmiana?.Invoke();
    }

    // Do pokazania w trybie demo: zapomnij, o czym już ostrzegaliśmy
    public async Task WyczyscHistorieAsync()
    {
        _historia.Clear();
        Aktualny = null;
        await pamiec.ZapiszAsync(KluczHistorii, _historia);
        Zmiana?.Invoke();
    }

    private async Task PobierzZdarzeniaAsync(bool pominOdswiezanieMapy = true)
    {
        if (_pobieranie || !kolejka.Online ||
            (Pozycja is null || !Filtry.Gps) && Filtry.Miejsca.Length == 0) return;
        // Mapa już odświeża zgłoszenia w tym samym czasie.
        if (pominOdswiezanieMapy && nav.ToBaseRelativePath(nav.Uri).Split('?', '#')[0].Length == 0) return;
        _pobieranie = true;
        try { await ocenianie.PobierzWszystkieAsync(); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JSException) { }
        finally { _pobieranie = false; }
    }

    private void PoOdswiezeniu() => _ = SprawdzAsync();

    private async Task SprawdzAsync()
    {
        var lista = ocenianie.Ostatnie;
        if (lista is null) return;

        var poz = Filtry.Gps ? Pozycja : null;
        var kandydaci = new List<(ZgloszenieWidok W, double Odl, bool? Przed, bool WStrefie, string? Miejsce)>();
        foreach (var w in lista)
        {
            if (!w.Otwarte || w.PunktPomocy || w.Kategoria.Wrazliwa ||
                Filtry.Kategorie is { } kategorie && !kategorie.Contains(w.Kategoria.Id)) continue;

            var promien = w.Ocena.PromienStrefyM;
            if (poz is not null)
            {
                var doSrodka = Geo.OdlegloscM(poz.Lat, poz.Lng, w.Z.Lat, w.Z.Lng);
                var doKrawedzi = Math.Max(0, doSrodka - promien);
                var kat = poz.Kierunek is { } k
                    ? Geo.RoznicaKatow(k, Geo.KierunekStopnie(poz.Lat, poz.Lng, w.Z.Lat, w.Z.Lng))
                    : (double?)null;
                var wStrefie = doSrodka <= promien;
                if (wStrefie || doKrawedzi <= (Filtry.PromienGpsM ?? ProgM(w.Ocena.Poziom)) && kat is not > 110)
                {
                    kandydaci.Add((w, doKrawedzi, wStrefie ? null : kat <= 60, wStrefie, null));
                    continue;
                }
            }

            var miejsce = Filtry.Miejsca
                .Select(p => (Miejsce: p, Odleglosc: Math.Max(0, Geo.OdlegloscM(p.Lat, p.Lng, w.Z.Lat, w.Z.Lng) - promien)))
                .Where(p => p.Odleglosc <= p.Miejsce.PromienM)
                .MinBy(p => p.Odleglosc);
            if (miejsce.Miejsce is not null)
                kandydaci.Add((w, miejsce.Odleglosc, null, false, miejsce.Miejsce.Nazwa));
        }

        kandydaci = kandydaci.OrderBy(k => k.W.Ocena.Poziom).ThenBy(k => k.Odl).ToList();

        // Odszedłeś od zdarzenia z banera – chowamy go
        if (Aktualny is not null && kandydaci.All(k => k.W.Z.Id != Aktualny.ZgloszenieId))
        {
            Aktualny = null;
            Zmiana?.Invoke();
        }

        foreach (var k in kandydaci)
        {
            var w = k.W;
            _historia.TryGetValue(w.Z.Id, out var h);
            bool nowy = h is null
                || w.Ocena.Poziom < h.Poziom                                  // poziom wzrósł
                || (Silny(w.Z.Status) && !Silny(h.Status))                    // zdarzenie potwierdzono
                || (k.WStrefie && !h.WStrefie);                               // wszedłeś w strefę
            if (!nowy) continue;

            _historia[w.Z.Id] = new Wpis(w.Ocena.Poziom, w.Z.Status, k.WStrefie);
            await pamiec.ZapiszAsync(KluczHistorii, _historia);

            Aktualny = Zbuduj(k.W, k.Odl, k.Przed, k.WStrefie, kandydaci.Count - 1, k.Miejsce);
            Zmiana?.Invoke();
            try { await js.InvokeVoidAsync("tarcza.alarm", (int)w.Ocena.Poziom, Aktualny.Tytul, Aktualny.Tresc, $"zgloszenia/{w.Z.Id}"); }
            catch (JSException) { }
            return;
        }

        // Ten sam alert – aktualizujemy odległość w trakcie marszu
        if (Aktualny is not null)
        {
            var biezacy = kandydaci.First(k => k.W.Z.Id == Aktualny.ZgloszenieId);
            Aktualny = Zbuduj(biezacy.W, biezacy.Odl, biezacy.Przed, biezacy.WStrefie, kandydaci.Count - 1, biezacy.Miejsce);
            Zmiana?.Invoke();
        }
    }

    private static bool Silny(StatusZgloszenia s) => s is StatusZgloszenia.Potwierdzone or StatusZgloszenia.Zweryfikowane;

    private static AlertBliskosci Zbuduj(ZgloszenieWidok w, double odl, bool? przed, bool wStrefie, int inne, string? miejsce)
    {
        string nazwa = w.Kategoria.Nazwa;
        string tytul = miejsce is not null ? $"Uwaga: {nazwa} w pobliżu miejsca {miejsce}" : wStrefie
            ? $"Jesteś w strefie zagrożenia: {nazwa}"
            : przed == true ? $"Uwaga: {nazwa} – {odl.Metry()} przed Tobą" : $"Uwaga: {nazwa} – {odl.Metry()} od Ciebie";

        string status = w.Z.Status switch
        {
            StatusZgloszenia.Potwierdzone => $"Potwierdza {w.Ocena.NiezaleznychZrodel} os.",
            StatusZgloszenia.Zweryfikowane => "Zweryfikowane przez moderatora.",
            StatusZgloszenia.Sporne => "Informacja sporna – część osób zaprzecza.",
            StatusZgloszenia.Nieaktualne => $"Brak nowych informacji od {w.Z.DataAktualizacji.Godzina()} – może być nieaktualne, ale to nie znaczy, że jest bezpiecznie.",
            _ => "Informacja niezweryfikowana."
        };
        string rada = wStrefie ? "Oddal się w bezpieczne miejsce." : "Omiń ten obszar.";
        if (w.Z.ZagrozenieZycia == Odpowiedz.Tak) rada += " W zagrożeniu życia dzwoń 112.";

        return new AlertBliskosci(w.Z.Id, tytul, $"{status} {rada}", w.Ocena.Poziom, w.Z.Status, odl, wStrefie, inne);
    }

    public void Dispose()
    {
        _spacer?.Dispose();
        _odswiezanie?.Dispose();
        ocenianie.Odswiezono -= PoOdswiezeniu;
        _uchwyt?.Dispose();
    }
}
