using Tarcza.Wspolne.Modele;

namespace Tarcza.Wspolne.Logika;

public record ZmianaPunktow(int UzytkownikId, int Zmiana, string Powod);

// CAŁA LOGIKA OCENIANIA W JEDNYM MIEJSCU (specyfikacja v2.0, rozdz. 5 i 6).
// Czyste C# bez zależności. Backend woła ją po każdej zmianie i zapisuje WynikOceny;
// frontend tylko wyświetla wynik (offline może policzyć szacunek "tymczasowy").
// Liczby to konfigurowalna propozycja, a nie standard ratunkowy.
public static class OcenaZgloszen
{
    public const string Wersja = "2.0-hackathon";

    // ---------- Ustawienia (śmiało zmieniajcie, potem podbijcie Wersja) ----------
    public const double PromienObiektuKrytycznegoM = 300;
    public const double PromienDuplikatuM = 200;

    public const int ProgPotwierdzenia = 70;        // pewność dla CORROBORATED (razem z ≥2 źródłami)
    public const int MinZrodelDoPotwierdzenia = 2;
    public const double ProgSporu = 0.6;            // siła zaprzeczeń dla DISPUTED
    public const int ProgWysokiejPewnosci = 60;     // "mocne ostrzeżenie" vs "do weryfikacji"

    // Anty-Sybil: nowe konto NIE jest z góry niewiarygodne, ale wszystkie nowe konta
    // razem mogą podnieść pewność najwyżej o 35 punktów.
    public const int DniNowegoKonta = 7;
    public const double LimitNowychKont = 0.35;

    public const int OknoTrenduMin = 30;
    public const double OczekiwaniePunktowNaGodzine = 0.25;
    public const double MaksOczekiwanie = 2;

    public const int PunktyZaPrawdziweZgloszenie = 5;
    public const int PunktyZaFalszyweZgloszenie = -10;  // kara większa niż nagroda – zniechęca do fałszywek
    public const int PunktyZaTrafnyGlos = 1;
    public const int PunktyZaNietrafnyGlos = -2;

    // ---------- Waga głosu (reputacja źródła) ----------
    // Backend ustawia ją przy zapisie: Zgloszenie.WagaAutora, Obserwacja.WagaAutora, Ocena.WagaGlosu.
    public static double WagaGlosu(Uzytkownik u, DateTime terazUtc)
    {
        if (u.Status == StatusKonta.Zablokowane) return 0;
        if (u.Rola is Rola.Moderator or Rola.Admin) return 0.9;

        // 0 pkt -> 0,1   100 pkt -> 0,6
        double waga = 0.1 + 0.5 * Math.Clamp(u.PunktyWiarygodnosci, 0, 100) / 100.0;

        if (!u.Zweryfikowany) waga *= 0.7;                 // brak potwierdzonego numeru (jeden numer = jedno konto)
        if (u.Status == StatusKonta.Duch) waga *= 0.3;     // konto, które "budzi się" po miesiącach (możliwe przejęcie)

        return Math.Round(waga, 3);
    }

    // ---------- Kto może zgłaszać i oceniać ----------
    // Decyzja zespołu: tylko konta z potwierdzoną tożsamością (mObywatel / Profil Zaufany / bank).
    // Mapę, alerty zbliżeniowe i alerty SMS widzi każdy. Ta sama reguła działa na serwerze i w aplikacji.
    public static string? PowodBlokadyZglaszania(Uzytkownik? u)
    {
        if (u is null) return "Brak konta.";
        if (u.Status == StatusKonta.Zablokowane) return "Konto zablokowane przez moderatora.";
        if (!u.TozsamoscPotwierdzona) return "Najpierw potwierdź tożsamość (mObywatel, Profil Zaufany albo bank).";
        return null;
    }

    public static bool MozeZglaszac(Uzytkownik? u) => PowodBlokadyZglaszania(u) is null;

    public static bool CzyNoweKonto(Uzytkownik u, DateTime terazUtc) =>
        (terazUtc - u.DataRejestracji).TotalDays < DniNowegoKonta;

    // Status konta na podstawie ostatniej aktywności (np. raz dziennie w backendzie)
    public static StatusKonta WyliczStatusKonta(Uzytkownik u, DateTime terazUtc)
    {
        if (u.Status == StatusKonta.Zablokowane) return StatusKonta.Zablokowane;
        double dni = (terazUtc - u.OstatniaAktywnosc).TotalDays;
        if (dni > 90) return StatusKonta.Duch;
        if (dni > 30) return StatusKonta.Nieaktywne;
        return StatusKonta.Aktywne;
    }

    public static bool CzyOtwarte(StatusZgloszenia s) => s is not (StatusZgloszenia.Rozwiazane or StatusZgloszenia.Falszywe);

    // ---------- Źródła ----------
    private record Zrodlo(int UzytkownikId, double Waga, bool Nowe);

    // Kto potwierdza: autor, autorzy dołączonych obserwacji i głosy "nadal jest".
    // Ta sama osoba liczy się RAZ (liczba zgłoszeń ≠ liczba niezależnych świadków).
    private static List<Zrodlo> Potwierdzajacy(Zgloszenie z)
    {
        var zaprzeczajacy = z.Oceny.Where(o => !o.CzyPotwierdza).Select(o => o.UzytkownikId).ToHashSet();
        var lista = new List<Zrodlo> { new(z.AutorId, z.WagaAutora, z.AutorNoweKonto) };
        lista.AddRange(z.Obserwacje.Select(o => new Zrodlo(o.AutorId, o.WagaAutora, o.ZNowegoKonta)));
        lista.AddRange(z.Oceny.Where(o => o.CzyPotwierdza).Select(o => new Zrodlo(o.UzytkownikId, o.WagaGlosu, o.ZNowegoKonta)));

        return lista
            .Where(x => !zaprzeczajacy.Contains(x.UzytkownikId))
            .GroupBy(x => x.UzytkownikId)
            .Select(g => g.MaxBy(x => x.Waga)!)
            .ToList();
    }

    private static List<Zrodlo> Zaprzeczajacy(Zgloszenie z) =>
        z.Oceny.Where(o => !o.CzyPotwierdza)
            .GroupBy(o => o.UzytkownikId)
            .Select(g => new Zrodlo(g.Key, g.Max(o => o.WagaGlosu), g.Any(o => o.ZNowegoKonta)))
            .ToList();

    // Łączna siła źródeł: 1 − Π(1 − waga). Nowe konta liczone osobno i przycięte do limitu.
    private static double Sila(List<Zrodlo> zrodla)
    {
        double brakStare = 1, brakNowe = 1;
        foreach (var z in zrodla)
        {
            if (z.Nowe) brakNowe *= 1 - z.Waga;
            else brakStare *= 1 - z.Waga;
        }
        double nowe = Math.Min(LimitNowychKont, 1 - brakNowe);
        return 1 - brakStare * (1 - nowe);
    }

    public static double SilaZaprzeczen(Zgloszenie z) => Sila(Zaprzeczajacy(z));

    // ---------- Confidence Score 0–100 ----------
    private static (int Pewnosc, int Zrodel, bool Stare, List<string> Skladniki) ObliczPewnosc(Zgloszenie z, Kategoria? k, DateTime teraz)
    {
        var skladniki = new List<string>();
        var za = Potwierdzajacy(z);
        var przeciw = Zaprzeczajacy(z);
        bool sameStare = za.Any(x => !x.Nowe);

        if (z.Decyzja == StatusZgloszenia.Zweryfikowane)
        {
            skladniki.Add("zweryfikowane przez moderatora");
            return (100, za.Count, sameStare, skladniki);
        }
        if (z.Decyzja == StatusZgloszenia.Falszywe)
        {
            skladniki.Add("moderator uznał zgłoszenie za fałszywe");
            return (0, za.Count, sameStare, skladniki);
        }

        double silaZa = Sila(za);
        double silaPrzeciw = Sila(przeciw);

        skladniki.Add(za.Count == 1
            ? "1 źródło (tylko autor)"
            : $"{za.Count} {Odmien(za.Count, "niezależne źródło", "niezależne źródła", "niezależnych źródeł")} – każda osoba liczy się raz");
        int nowych = za.Count(x => x.Nowe) + przeciw.Count(x => x.Nowe);
        if (nowych > 0)
            skladniki.Add($"nowe konta ({nowych}) razem najwyżej +{LimitNowychKont * 100:0} pkt");
        if (przeciw.Count > 0)
            skladniki.Add($"zaprzeczenia ({przeciw.Count}): −{Math.Round(silaPrzeciw * 100)}%");

        // Aktualność: od ostatniego sygnału "nadal jest". Zegar telefonu nie może tego poprawić.
        var sygnaly = new List<DateTime> { Min(z.DataObserwacji, z.DataOdebrania) };
        sygnaly.AddRange(z.Obserwacje.Select(o => Min(o.DataObserwacji, o.DataOdebrania)));
        sygnaly.AddRange(z.Oceny.Where(o => o.CzyPotwierdza).Select(o => o.Data));
        double wiekMin = (teraz - sygnaly.Max()).TotalMinutes;
        double polowaTtl = Math.Max(10, (k?.CzasWaznosciMin ?? 120) / 2.0);
        double aktualnosc = wiekMin <= polowaTtl ? 1 : Math.Max(0.6, 1 - 0.4 * (wiekMin - polowaTtl) / polowaTtl);
        if (aktualnosc < 1) skladniki.Add($"ostatnie potwierdzenie {Math.Round(wiekMin)} min temu (×{F(aktualnosc)})");

        // Jakość lokalizacji
        double gps = z.DokladnoscM switch
        {
            null => 0.95,
            <= 50 => 1,
            <= 200 => 0.95,
            _ => 0.85
        };
        skladniki.Add(z.DokladnoscM is { } d ? $"GPS ±{d} m" : "miejsce zaznaczone ręcznie");

        // Podejrzany czas z telefonu (z przyszłości albo sprzed doby)
        double czas = CzyPodejrzanyCzas(z) ? 0.9 : 1;
        if (czas < 1) skladniki.Add("podejrzany czas z telefonu (×0,9)");

        int pewnosc = (int)Math.Round(100 * silaZa * (1 - silaPrzeciw) * aktualnosc * gps * czas);
        return (Math.Clamp(pewnosc, 0, 100), za.Count, sameStare, skladniki);
    }

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;

    // Liczby po polsku (przecinek) niezależnie od języka przeglądarki/serwera
    private static string F(double x) => x.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',');

    private static bool CzyPodejrzanyCzas(Zgloszenie z) =>
        z.DataObserwacji > z.DataOdebrania.AddMinutes(5) || z.DataOdebrania - z.DataObserwacji > TimeSpan.FromHours(24);

    // ---------- Manipulation Risk (osobno od pewności) ----------
    private static (RyzykoManipulacji, List<string>) ObliczRyzyko(Zgloszenie z)
    {
        var powody = new List<string>();
        int punkty = 0;
        var za = Potwierdzajacy(z);
        var przeciw = Zaprzeczajacy(z);
        int wszyscy = za.Count + przeciw.Count;
        int nowych = za.Count(x => x.Nowe) + przeciw.Count(x => x.Nowe);

        if (nowych >= 3 && nowych * 2 >= wszyscy)
        {
            punkty += 2;
            powody.Add($"{nowych} z {wszyscy} głosów pochodzi z kont młodszych niż {DniNowegoKonta} dni");
        }

        var daty = z.Oceny.Select(o => o.Data).OrderBy(d => d).ToList();
        for (int i = 0; i + 4 < daty.Count; i++)
        {
            if (daty[i + 4] - daty[i] <= TimeSpan.FromMinutes(5))
            {
                punkty += 1;
                powody.Add("nagły wysyp głosów (5 w ciągu 5 minut)");
                break;
            }
        }

        if (Sila(za) >= 0.5 && Sila(przeciw) >= 0.5)
        {
            punkty += 1;
            powody.Add("silne głosy za i przeciw jednocześnie");
        }

        if (z.WagaAutora <= 0.2)
        {
            punkty += 1;
            powody.Add("autor ma niską wagę (niska wiarygodność, uśpione albo niezweryfikowane konto)");
        }

        if (CzyPodejrzanyCzas(z))
        {
            punkty += 1;
            powody.Add("czas z telefonu nie zgadza się z czasem serwera");
        }

        var ryzyko = punkty switch
        {
            0 => RyzykoManipulacji.Niskie,
            <= 2 => RyzykoManipulacji.Srednie,
            _ => RyzykoManipulacji.Wysokie
        };
        return (ryzyko, powody);
    }

    // ---------- Status (UNVERIFIED … FALSE_REPORT) ----------
    // Wołać po każdej zmianie zdarzenia (i np. co minutę w tle).
    // Masowe zaprzeczenia NIE usuwają zdarzenia (DISPUTED), a głosy nigdy nie dają VERIFIED.
    public static void AktualizujStatus(Zgloszenie z, Kategoria? k, DateTime teraz)
    {
        if (z.Decyzja == StatusZgloszenia.Rozwiazane) { z.Status = StatusZgloszenia.Rozwiazane; return; }
        if (z.Decyzja == StatusZgloszenia.Falszywe) { z.Status = StatusZgloszenia.Falszywe; return; }
        if (teraz >= z.WygasaO) { z.Status = StatusZgloszenia.Nieaktualne; return; }   // STALE ≠ RESOLVED
        if (z.Decyzja == StatusZgloszenia.Zweryfikowane) { z.Status = StatusZgloszenia.Zweryfikowane; return; }
        if (SilaZaprzeczen(z) >= ProgSporu) { z.Status = StatusZgloszenia.Sporne; return; }

        var (pewnosc, zrodel, sameStare, _) = ObliczPewnosc(z, k, teraz);
        z.Status = pewnosc >= ProgPotwierdzenia && zrodel >= MinZrodelDoPotwierdzenia && sameStare
            ? StatusZgloszenia.Potwierdzone
            : StatusZgloszenia.Niezweryfikowane;
    }

    // ---------- Priority Score ----------
    public static double MnoznikSkali(Skala s) => s switch
    {
        Skala.Lokalna => 1.3,
        Skala.WiekszyObszar => 1.7,
        Skala.Rozlegla => 2.0,
        Skala.BardzoDuza => 2.5,
        _ => 1.0   // punktowa albo nieznana
    };

    public static double MnoznikWplywu(Wplyw w) => w switch
    {
        Wplyw.Potencjalny => 1.3,
        Wplyw.Zagrozony => 1.5,
        Wplyw.Powazny => 2.0,
        _ => 1.0
    };

    public static double MnoznikTrendu(Trend t) => t switch
    {
        Trend.Poprawa => 0.8,
        Trend.Pogorszenie => 1.3,
        Trend.Szybkie => 1.5,
        Trend.Gwaltowne => 2.0,
        _ => 1.0
    };

    // Klasyfikacja PRZED zaokrągleniem
    public static PoziomPriorytetu Klasyfikuj(double priorytet) => priorytet switch
    {
        >= 15 => PoziomPriorytetu.Krytyczne,
        >= 8 => PoziomPriorytetu.Pilne,
        >= 4 => PoziomPriorytetu.Wazne,
        _ => PoziomPriorytetu.Drobne
    };

    // Promień strefy na mapie: z zasięgu, a gdy nieznany – domyślny dla kategorii
    public static int PromienStrefy(Skala s, Kategoria? k) => s switch
    {
        Skala.Punktowa => 50,
        Skala.Lokalna => 150,
        Skala.WiekszyObszar => 400,
        Skala.Rozlegla => 1000,
        Skala.BardzoDuza => 2500,
        _ => k?.PromienStrefyM ?? 150
    };

    // Trend z głosów "gorzej / lepiej" – tylko z kont, które nie są nowe, z ostatnich 30 min
    public static Trend AutoTrend(Zgloszenie z, DateTime teraz)
    {
        var swieze = z.Oceny.Where(o => o.CzyPotwierdza && !o.ZNowegoKonta && (teraz - o.Data).TotalMinutes <= OknoTrenduMin).ToList();
        int gorzej = swieze.Where(o => o.Zmiana == Trend.Pogorszenie).Select(o => o.UzytkownikId).Distinct().Count();
        int lepiej = swieze.Where(o => o.Zmiana == Trend.Poprawa).Select(o => o.UzytkownikId).Distinct().Count();
        if (gorzej >= 2 && gorzej > lepiej) return Trend.Pogorszenie;
        if (lepiej >= 2 && gorzej == 0) return Trend.Poprawa;
        return Trend.Stabilny;
    }

    // ---------- Pełna ocena ----------
    public static WynikOceny Ocen(Zgloszenie z, Kategoria? k, IEnumerable<ObiektKrytyczny> obiekty, DateTime teraz)
    {
        var w = new WynikOceny { WersjaKonfiguracji = Wersja, ObliczonoO = teraz };
        bool otwarte = CzyOtwarte(z.Status);

        // Pewność i ryzyko
        var (pewnosc, zrodel, _, skladniki) = ObliczPewnosc(z, k, teraz);
        w.Pewnosc = pewnosc;
        w.NiezaleznychZrodel = zrodel;
        w.SkladnikiPewnosci = skladniki;
        (w.Ryzyko, w.PowodyRyzyka) = ObliczRyzyko(z);

        // Base Weight
        double baza = k?.PunktPomocy == true ? 0 : k?.WagaBazowa ?? 3;
        if (z.ZagrozenieZycia == Odpowiedz.Tak && baza < 15)
        {
            baza = 15;
            w.Uzasadnienie.Add("zgłoszono zagrożenie życia: waga 15");
        }
        else
        {
            w.Uzasadnienie.Add($"{k?.Nazwa ?? "Kategoria"}: waga {F(baza)}");
        }
        w.Baza = baza;

        // Scale
        w.MnoznikSkali = MnoznikSkali(z.Skala);
        w.SkalaNiepewna = z.Skala == Skala.NieWiem;
        w.Uzasadnienie.Add(w.SkalaNiepewna
            ? "zasięg nieznany (×1, niepewne)"
            : $"zasięg: {NazwaSkali(z.Skala)} (×{F(w.MnoznikSkali)})");

        // Critical Infrastructure: sama bliskość = najwyżej "potencjalny"
        ObiektKrytyczny? najblizszy = null;
        double? odleglosc = null;
        foreach (var o in obiekty)
        {
            double d = Geo.OdlegloscM(z.Lat, z.Lng, o.Lat, o.Lng);
            if (d <= PromienObiektuKrytycznegoM && (odleglosc is null || d < odleglosc))
            {
                najblizszy = o;
                odleglosc = d;
            }
        }
        w.NajblizszyObiekt = najblizszy?.Nazwa;
        w.OdlegloscObiektuM = odleglosc is null ? null : Math.Round(odleglosc.Value);

        var wplyw = z.OcenaWplywu ?? (najblizszy is null ? Wplyw.Brak : Wplyw.Potencjalny);
        w.MnoznikWplywu = MnoznikWplywu(wplyw);
        if (z.OcenaWplywu is not null)
            w.Uzasadnienie.Add($"wpływ na obiekt (ocena moderatora): {NazwaWplywu(wplyw)} (×{F(w.MnoznikWplywu)})");
        else if (najblizszy is not null)
            w.Uzasadnienie.Add($"w pobliżu: {najblizszy.Nazwa}, {w.OdlegloscObiektuM} m – potencjalny wpływ (×1,3)");

        // Trend
        var trend = z.OcenaTrendu ?? AutoTrend(z, teraz);
        w.MnoznikTrendu = MnoznikTrendu(trend);
        if (trend != Trend.Stabilny)
            w.Uzasadnienie.Add($"trend{(z.OcenaTrendu is null ? " (z głosów mieszkańców)" : " (ocena moderatora)")}: {NazwaTrendu(trend)} (×{F(w.MnoznikTrendu)})");

        // Waiting Score: zegar SERWERA, nie telefonu. Brak aktualizacji nie obniża priorytetu.
        if (otwarte)
        {
            double godziny = Math.Max(0, (teraz - z.DataOdebrania).TotalHours);
            w.Oczekiwanie = Math.Round(Math.Min(MaksOczekiwanie, godziny * OczekiwaniePunktowNaGodzine), 2);
            if (w.Oczekiwanie >= 0.01) w.Uzasadnienie.Add($"czeka {Math.Round(godziny * 60)} min na weryfikację (+{F(w.Oczekiwanie)})");
        }

        double surowy = w.Baza * w.MnoznikSkali * w.MnoznikWplywu * w.MnoznikTrendu;
        double priorytet = surowy + w.Oczekiwanie;
        w.Poziom = Klasyfikuj(priorytet);           // najpierw klasyfikacja…
        w.Priorytet = Math.Round(priorytet, 2);     // …potem zaokrąglenie do wyświetlenia
        w.P1PrzezOczekiwanie = surowy < 15 && priorytet >= 15;
        if (w.P1PrzezOczekiwanie) w.Uzasadnienie.Add("P1 tylko przez czas oczekiwania – wymaga ponownej oceny");

        // Komunikat dla mieszkańca: priorytet i pewność osobno, nie mnożymy ich
        bool wysoki = w.Poziom is PoziomPriorytetu.Krytyczne or PoziomPriorytetu.Pilne;
        bool pewne = w.Pewnosc >= ProgWysokiejPewnosci && z.Status is not (StatusZgloszenia.Sporne or StatusZgloszenia.Nieaktualne);
        w.Ostrzezenie = !otwarte ? RodzajOstrzezenia.Zamkniete
            : k?.PunktPomocy == true ? RodzajOstrzezenia.PunktPomocy
            : (wysoki, pewne) switch
            {
                (true, true) => RodzajOstrzezenia.MocneOstrzezenie,
                (true, false) => RodzajOstrzezenia.DoWeryfikacji,
                (false, true) => RodzajOstrzezenia.Informacja,
                _ => RodzajOstrzezenia.NiepewnaInformacja
            };

        w.PromienStrefyM = PromienStrefy(z.Skala, k);
        return w;
    }

    // ---------- Czas życia (TTL) ----------
    // Liczony od czasu SERWERA, żeby fałszywy zegar telefonu nic nie dawał
    public static DateTime CzasWygasniecia(DateTime dataOdebrania, Kategoria? kategoria) =>
        dataOdebrania.AddMinutes(kategoria?.CzasWaznosciMin ?? 120);

    // Potwierdzenie przedłuża życie zdarzenia (jak w Yanosiku) – także nieaktualnego
    public static DateTime PrzedluzWaznosc(Zgloszenie z, Kategoria? kategoria, DateTime terazUtc)
    {
        var nowy = terazUtc.AddMinutes((kategoria?.CzasWaznosciMin ?? 120) / 2.0);
        return nowy > z.WygasaO ? nowy : z.WygasaO;
    }

    // ---------- Punkty po PIERWSZEJ decyzji moderatora ----------
    // Zweryfikowane / Rozwiazane = prawda, Falszywe = fałszywe zgłoszenie.
    public static IReadOnlyList<ZmianaPunktow> PunktyPoDecyzji(Zgloszenie z, StatusZgloszenia decyzja)
    {
        var zmiany = new List<ZmianaPunktow>();
        bool prawda = decyzja is StatusZgloszenia.Zweryfikowane or StatusZgloszenia.Rozwiazane;
        bool falsz = decyzja == StatusZgloszenia.Falszywe;
        if (!prawda && !falsz) return zmiany;

        var zglaszajacy = new[] { z.AutorId }.Concat(z.Obserwacje.Select(o => o.AutorId)).Distinct().ToList();
        foreach (var id in zglaszajacy)
        {
            zmiany.Add(prawda
                ? new ZmianaPunktow(id, PunktyZaPrawdziweZgloszenie, "zgłoszenie potwierdzone przez moderatora")
                : new ZmianaPunktow(id, PunktyZaFalszyweZgloszenie, "zgłoszenie uznane za fałszywe"));
        }

        foreach (var o in z.Oceny.Where(o => !zglaszajacy.Contains(o.UzytkownikId)))
        {
            bool trafny = o.CzyPotwierdza == prawda;
            zmiany.Add(trafny
                ? new ZmianaPunktow(o.UzytkownikId, PunktyZaTrafnyGlos, "trafna ocena zgłoszenia")
                : new ZmianaPunktow(o.UzytkownikId, PunktyZaNietrafnyGlos, "nietrafna ocena zgłoszenia"));
        }

        return zmiany;
    }

    public static int NowePunkty(int stare, int zmiana) => Math.Clamp(stare + zmiana, 0, 100);

    // ---------- Agregacja / duplikaty ----------
    // Otwarte zdarzenia tej samej kategorii w promieniu 200 m, najbliższe pierwsze.
    // Front proponuje "potwierdź istniejące", a backend i tak dołącza nowe zgłoszenie jako Obserwację.
    public static List<Zgloszenie> ZnajdzPodobne(int kategoriaId, double lat, double lng, IEnumerable<Zgloszenie> zgloszenia) =>
        zgloszenia
            .Where(z => CzyOtwarte(z.Status) && z.KategoriaId == kategoriaId)
            .Select(z => (z, d: Geo.OdlegloscM(lat, lng, z.Lat, z.Lng)))
            .Where(x => x.d <= PromienDuplikatuM)
            .OrderBy(x => x.d)
            .Select(x => x.z)
            .ToList();

    // ---------- Odmiana przez liczby: 1 źródło, 3 źródła, 5 źródeł (12–14 też "wiele") ----------
    public static string Odmien(int n, string jeden, string kilka, string wiele)
    {
        if (n == 1) return jeden;
        int r10 = Math.Abs(n) % 10, r100 = Math.Abs(n) % 100;
        return r10 is >= 2 and <= 4 && r100 is < 12 or > 14 ? kilka : wiele;
    }

    // ---------- Nazwy do uzasadnień ----------
    public static string NazwaSkali(Skala s) => s switch
    {
        Skala.Punktowa => "punktowy",
        Skala.Lokalna => "lokalny",
        Skala.WiekszyObszar => "większy obszar",
        Skala.Rozlegla => "rozległy",
        Skala.BardzoDuza => "bardzo duży",
        _ => "nieznany"
    };

    public static string NazwaWplywu(Wplyw w) => w switch
    {
        Wplyw.Potencjalny => "potencjalny",
        Wplyw.Zagrozony => "zagrożenie obiektu",
        Wplyw.Powazny => "poważne zagrożenie ciągłości",
        _ => "brak"
    };

    public static string NazwaTrendu(Trend t) => t switch
    {
        Trend.Poprawa => "poprawa",
        Trend.Pogorszenie => "pogorszenie",
        Trend.Szybkie => "szybkie pogorszenie",
        Trend.Gwaltowne => "gwałtowne pogorszenie",
        _ => "stabilny"
    };
}
