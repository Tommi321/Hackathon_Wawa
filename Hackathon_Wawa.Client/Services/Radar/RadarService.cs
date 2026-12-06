using System.Globalization;
using Hackathon_Wawa.Shared.Radar;
using Microsoft.JSInterop;
using Tarcza.Services.Korytarz;
using Tarcza.Wspolne.Logika.Korytarz;
using Tarcza.Wspolne.Modele;

namespace Tarcza.Services.Radar;

// Symulowany mieszkaniec na mapie demo i jego wynik geofencingu (null = poza stożkami)
public sealed record OsobaSymulowana(string Id, GeoPunkt Miejsce, OcenaPunktu? Ocena);

// PASYWNY RADAR ROZCHODZENIA SIĘ KRYZYSU – stan po stronie telefonu.
// Zgłoszenia (z serwera, Twoje niewysłane i demo) → silnik (Hackathon_Wawa.Shared.Radar) → zjawiska ze stożkami
// 15/30/60 min → geofencing: wyprzedzający alert tylko dla osób w stożku.
// Wszystko liczone lokalnie: działa bez internetu (wiatr z pamięci albo domyślny, teren z modelu offline).
public sealed class RadarService : IDisposable
{
    private static readonly TimeSpan OkresPrzeliczania = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan OkresDemo = TimeSpan.FromSeconds(10);
    private static readonly CultureInfo Pl = CultureInfo.GetCultureInfo("pl-PL");

    // Domyślne miejsce demo bez GPS – Śródmieście (Pałac Kultury)
    private static readonly GeoPunkt KotwicaDemo = new(52.2318, 21.0060);

    private readonly Ocenianie ocenianie;
    private readonly KolejkaOfflineService kolejka;
    private readonly AlertyService alerty;
    private readonly PogodaService pogoda;
    private readonly IJSRuntime js;
    private readonly SilnikPropagacji silnik;
    private readonly IModelTerenu teren = new ModelTerenuWarszawy();

    private readonly List<Odczyt> demo = [];
    private List<(string Id, GeoPunkt Miejsce)> symulowani = [];
    private readonly HashSet<string> zaalarmowano = [];               // zjawiska, o których był już dźwięk/wibracja
    private readonly Dictionary<string, int> odrzucone = [];          // zjawisko → stożek, przy którym kliknięto "Rozumiem"
    private List<Kategoria>? kategorie;
    private Task? inicjalizacja;
    private Timer? zegar;
    private bool przeliczam;
    private bool ponow;

    public RadarService(Ocenianie ocenianie, KolejkaOfflineService kolejka, AlertyService alerty,
        PogodaService pogoda, IJSRuntime js, IConfiguration konfiguracja)
    {
        this.ocenianie = ocenianie;
        this.kolejka = kolejka;
        this.alerty = alerty;
        this.pogoda = pogoda;
        this.js = js;

        // Wiatr na wypadek braku pomiaru – "Radar:WiatrDomyslny" w wwwroot/appsettings.json
        var ustawienia = new UstawieniaRadaru();
        var sekcja = konfiguracja.GetSection("Radar:WiatrDomyslny");
        if (double.TryParse(sekcja["KierunekZ"], CultureInfo.InvariantCulture, out var kierunek) &&
            double.TryParse(sekcja["PredkoscMs"], CultureInfo.InvariantCulture, out var predkosc))
            ustawienia = ustawienia with { WiatrDomyslny = new WiatrRadaru(kierunek, predkosc, Domyslny: true) };
        silnik = new SilnikPropagacji(ustawienia);
    }

    // ---------- Stan dla UI ----------

    public IReadOnlyList<Zjawisko> Zjawiska { get; private set; } = [];

    // Najpilniejsze zagrożenie w Twojej lokalizacji (null = jesteś poza wszystkimi stożkami)
    public OcenaPunktu? Alert { get; private set; }

    // Baner pokazujemy, dopóki go nie zamkniesz – wraca, gdy trafisz do węższego (pilniejszego) stożka
    public bool AlertWidoczny => Alert is { } a && !(odrzucone.TryGetValue(a.Zjawisko.Id, out var stozek) && a.Stozek >= stozek);

    // "Ty" w trybie demo, gdy telefon nie podaje lokalizacji
    public GeoPunkt? PozycjaDemo { get; private set; }

    public GeoPunkt? PozycjaUzytkownika => alerty.Pozycja is { } p ? new GeoPunkt(p.Lat, p.Lng) : PozycjaDemo;

    public IReadOnlyList<OsobaSymulowana> Osoby { get; private set; } = [];

    public bool DemoAktywne => demo.Count > 0;

    public WiatrRadaru? Wiatr { get; private set; }

    public DateTime? PrzeliczonoUtc { get; private set; }

    // Mapa ma się przybliżyć do zjawisk (np. po uruchomieniu demo)
    public int Dopasowanie { get; private set; }

    public event Action? Zmiana;

    // ---------- Cykl życia (wywołuje MainLayout) ----------

    public Task InicjalizujAsync() => inicjalizacja ??= StartAsync();

    private async Task StartAsync()
    {
        ocenianie.Odswiezono += PoZmianieDanych;
        kolejka.Zmiana += PoZmianieDanych;
        alerty.Zmiana += PoZmianiePozycji;
        zegar = new Timer(_ => _ = PrzeliczAsync(), null, OkresPrzeliczania, OkresPrzeliczania);
        await PrzeliczAsync();
    }

    // ---------- Tryb demo ----------

    // Para zgłoszeń skażenia: A 6 min temu, B 400 m dalej teraz – w Twoją stronę (albo symulowanego "Ty").
    // Kierunek: na płn.-wsch., chyba że silny wiatr wieje wyraźnie gdzie indziej – wtedy z wiatrem (realistycznie).
    public async Task SymulujKryzysAsync()
    {
        await InicjalizujAsync();
        var gps = alerty.Pozycja is { } p ? new GeoPunkt(p.Lat, p.Lng) : (GeoPunkt?)null;
        var ty = gps ?? KotwicaDemo;
        PozycjaDemo = gps is null ? ty : null;

        Wiatr = await WiatrAsync(ty);
        double kierunek = Wiatr is { Domyslny: false, PredkoscMs: >= 1 } w && GeoRadar.RoznicaKatow(w.KierunekDo, 45) > 60 ? w.KierunekDo : 45;

        var teraz = DateTime.UtcNow;
        var a = GeoRadar.Przesun(ty, (kierunek + 180) % 360, 1500);
        var b = GeoRadar.Przesun(a, kierunek, 400);
        demo.Clear();
        demo.Add(new Odczyt("demo-a", TypZjawiska.Chemiczne, a, teraz.AddMinutes(-6), Symulowana: true));
        demo.Add(new Odczyt("demo-b", TypZjawiska.Chemiczne, b, teraz, Symulowana: true));

        // Symulowani mieszkańcy w promieniu ~3 km – część dostanie alert, część nie
        var los = new Random(2026);
        symulowani = Enumerable.Range(1, 16)
            .Select(i => ($"osoba-{i}", GeoRadar.Przesun(ty, los.NextDouble() * 360, 350 + los.NextDouble() * 2900)))
            .ToList();

        foreach (var id in odrzucone.Keys.Where(k => k.Contains("demo")).ToList()) odrzucone.Remove(id);
        zaalarmowano.RemoveWhere(k => k.Contains("demo"));
        Dopasowanie++;
        zegar?.Change(OkresDemo, OkresDemo);
        await PrzeliczAsync();
    }

    public async Task ZakonczDemoAsync()
    {
        demo.Clear();
        symulowani = [];
        PozycjaDemo = null;
        zegar?.Change(OkresPrzeliczania, OkresPrzeliczania);
        await PrzeliczAsync();
    }

    public void ZamknijAlert()
    {
        if (Alert is { } a) odrzucone[a.Zjawisko.Id] = a.Stozek;
        Zmiana?.Invoke();
    }

    // ---------- Stożek 60 min jako strefa do ominięcia w "Bezpiecznym korytarzu" ----------

    public IEnumerable<StrefaRazenia> StrefyDoOminiecia() => Zjawiska.Select(z => new StrefaRazenia(
        $"radar-{z.Id}", null, $"Prognoza: {z.Typ.Nazwa().ToLowerInvariant()} (60 min)", "bi-radar", Rodzaj(z.Typ),
        new PunktGeo(z.Pozycja.Lat, z.Pozycja.Lng),
        z.Najwiekszy.Obrys.Select(p => new PunktGeo(p.Lat, p.Lng)).ToList(),
        ZaleznaOdWiatru: z.Typ != TypZjawiska.Zalanie, WiatrNieznany: z.Wiatr.Domyslny, Potwierdzona: false,
        ZasiegM: GeoRadar.OdlegloscM(z.Pozycja, z.Najwiekszy.SrodekCzola) + z.Najwiekszy.PromienCzolaM,
        Opis: Tekst($"Stożek predykcji radaru: dokąd zjawisko może dotrzeć w 60 min ({z.PredkoscMs * 3.6:0.0} km/h, kierunek {GeoRadar.Kierunek(z.Azymut)}).")));

    // ---------- Teksty alertu (baner i powiadomienie systemowe) ----------

    public static string Tytul(OcenaPunktu o) => o.MinutyDoDotarcia == 0
        ? $"{o.Zjawisko.Typ.Nazwa()} – jesteś w zasięgu"
        : $"{o.Zjawisko.Typ.Nazwa()} zbliża się – dotrze za ok. {o.MinutyDoDotarcia} min";

    public static string Tresc(OcenaPunktu o)
    {
        var z = o.Zjawisko;
        // Skróty kierunków kończą się kropką ("wsch."), więc nie stawiamy ich na końcu zdania
        string ruch = Tekst($"Przemieszcza się w kierunku {GeoRadar.Kierunek(z.Azymut)} z prędkością {z.PredkoscMs * 3.6:0.0} km/h.");
        string rada = z.Typ == TypZjawiska.Zalanie
            ? $"Wyjdź w kierunku {GeoRadar.Kierunek(o.KierunekUcieczki)} na wyżej położony teren."
            : $"Opuść strefę w poprzek kierunku ruchu – w kierunku {GeoRadar.Kierunek(o.KierunekUcieczki)} (ok. {Metry(o.DystansDoWyjsciaM)}).";
        if (z.Typ == TypZjawiska.Chemiczne) rada += " Nie idź z wiatrem. Jeśli nie zdążysz – zostań w budynku, zamknij okna.";
        return $"{ruch} {rada}";
    }

    // ---------- Przeliczanie ----------

    public async Task PrzeliczAsync()
    {
        if (przeliczam)
        {
            ponow = true;
            return;
        }
        przeliczam = true;
        try
        {
            if (ocenianie.Ostatnie is null && kolejka.Online)
            {
                try { await ocenianie.PobierzWszystkieAsync(); }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { }
            }
            do
            {
                ponow = false;
                var odczyty = await OdczytyAsync();
                var teraz = DateTime.UtcNow;
                if (odczyty.Count >= 2)
                {
                    Wiatr = await WiatrAsync(odczyty.MaxBy(o => o.CzasUtc)!.Miejsce);
                    Zjawiska = silnik.Wyznacz(odczyty, new ModelSrodowiska(Wiatr, teren), teraz);
                }
                else
                {
                    Zjawiska = [];
                }
                OcenPozycje();
                PrzeliczonoUtc = teraz;
            } while (ponow);
        }
        catch (Exception ex)
        {
            // Praca w tle – błąd radaru nie może wyłączyć aplikacji; zostaje ostatni wynik
            Console.Error.WriteLine($"Radar: {ex}");
        }
        finally
        {
            przeliczam = false;
        }
        Zmiana?.Invoke();
        await AlarmujAsync();
    }

    private void OcenPozycje()
    {
        Alert = PozycjaUzytkownika is { } ty ? silnik.OcenNajpilniejsze(Zjawiska, ty) : null;
        Osoby = symulowani.Select(o => new OsobaSymulowana(o.Id, o.Miejsce, silnik.OcenNajpilniejsze(Zjawiska, o.Miejsce))).ToList();
    }

    // Dźwięk i wibracja raz na zjawisko (i ponownie, gdy wejdziesz do węższego stożka)
    private async Task AlarmujAsync()
    {
        if (Alert is not { } a || !AlertWidoczny) return;
        string klucz = $"{a.Zjawisko.Id}:{a.Stozek}";
        if (!zaalarmowano.Add(klucz)) return;
        try { await js.InvokeVoidAsync("tarcza.alarm", 1, Tytul(a), Tresc(a), "korytarz?ucieczka=1"); }
        catch (JSException) { }
    }

    private async Task<List<Odczyt>> OdczytyAsync()
    {
        kategorie ??= await ocenianie.KategorieAsync();
        var lista = new List<Odczyt>(demo);

        foreach (var w in ocenianie.Ostatnie ?? [])
        {
            // Kategorie wrażliwe pomijamy – prognoza zdradzałaby, gdzie jest osoba
            if (!w.Otwarte || w.PunktPomocy || w.Kategoria.Wrazliwa || Typ(w.Kategoria) is not { } typ) continue;
            lista.Add(new Odczyt($"z{w.Z.Id}", typ, new GeoPunkt(w.Z.Lat, w.Z.Lng), Czas(w.Z.DataObserwacji, w.Z.DataOdebrania)));
        }

        // Twoje zgłoszenia, które czekają na wysłanie – to też odczyty czujnika
        foreach (var op in kolejka.OczekujaceZgloszenia)
        {
            if (op.Zgloszenie is not { } z || kategorie.FirstOrDefault(k => k.Id == z.KategoriaId) is not { } kategoria ||
                Typ(kategoria) is not { } typ) continue;
            lista.Add(new Odczyt($"l{op.Id:N}", typ, new GeoPunkt(z.Lat, z.Lng), Czas(z.DataObserwacji, op.Utworzono)));
        }
        return lista;
    }

    // Wiatr z Open-Meteo (pamięć 15 min, w telefonie do 6 h); bez pomiaru – domyślny z konfiguracji
    private async Task<WiatrRadaru> WiatrAsync(GeoPunkt gdzie)
    {
        var w = await pogoda.PobierzAsync(new PunktGeo(gdzie.Lat, gdzie.Lng), kolejka.Online);
        return w is null ? silnik.Ustawienia.WiatrDomyslny : new WiatrRadaru(w.KierunekZ, w.PredkoscMs, Domyslny: false);
    }

    private void PoZmianieDanych() => _ = PrzeliczAsync();

    // Ruch użytkownika: tylko geofencing, bez ponownej korelacji
    private void PoZmianiePozycji()
    {
        if (alerty.Pozycja is not null) PozycjaDemo = null;
        OcenPozycje();
        Zmiana?.Invoke();
        _ = AlarmujAsync();
    }

    private static TypZjawiska? Typ(Kategoria k) => StrefyRazenia.RodzajDla(k) switch
    {
        RodzajZagrozenia.Pozar => TypZjawiska.Pozar,
        RodzajZagrozenia.Chemiczne => TypZjawiska.Chemiczne,
        RodzajZagrozenia.Zalanie => TypZjawiska.Zalanie,
        _ => null
    };

    public static RodzajZagrozenia Rodzaj(TypZjawiska t) => t switch
    {
        TypZjawiska.Pozar => RodzajZagrozenia.Pozar,
        TypZjawiska.Chemiczne => RodzajZagrozenia.Chemiczne,
        _ => RodzajZagrozenia.Zalanie
    };

    // Czas obserwacji z telefonu; podejrzany (pusty albo z przyszłości) → czas odebrania
    private static DateTime Czas(DateTime obserwacja, DateTime zapas) =>
        obserwacja != default && obserwacja <= DateTime.UtcNow.AddMinutes(5) ? obserwacja : zapas;

    private static string Metry(double m) => m < 1000 ? Tekst($"{m:0} m") : Tekst($"{m / 1000:0.0} km");

    private static string Tekst(FormattableString f) => f.ToString(Pl);

    public void Dispose()
    {
        zegar?.Dispose();
        ocenianie.Odswiezono -= PoZmianieDanych;
        kolejka.Zmiana -= PoZmianieDanych;
        alerty.Zmiana -= PoZmianiePozycji;
    }
}
