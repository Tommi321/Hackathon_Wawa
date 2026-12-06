using System.Globalization;

namespace Hackathon_Wawa.Shared.Radar;

// PASYWNY RADAR ROZCHODZENIA SIĘ KRYZYSU
// Zgłoszenia mieszkańców to sieć czujników. Kilka zgłoszeń tego samego typu, bliskich w czasie
// i przestrzeni, łączymy w jedno przemieszczające się zjawisko:
//   1. korelacja  – ten sam typ, okno czasu, odległość, fizycznie możliwa prędkość, spójny kurs,
//   2. kinematyka – wektor ruchu z położeń (haversine/azymut; od 3 zgłoszeń regresja liniowa x(t), y(t)),
//   3. otoczenie  – poprawka wektora o wiatr i spadek terenu (waga zależy od typu zjawiska),
//   4. prognoza   – stożki 15/30/60 min: otoczka koła wokół czoła teraz i koła w miejscu za T minut;
//                   kąt rozproszenia rośnie z horyzontem i z niepewnością (mało zgłoszeń, niezgodność z wiatrem).
// Czysty C#, bez sieci – liczy tak samo w przeglądarce (offline) i na serwerze.
public sealed class SilnikPropagacji(UstawieniaRadaru? ustawienia = null)
{
    private const int WierzcholkiKola = 36;
    private static readonly CultureInfo Pl = CultureInfo.GetCultureInfo("pl-PL");

    public UstawieniaRadaru Ustawienia { get; } = ustawienia ?? new UstawieniaRadaru();

    public IReadOnlyList<Zjawisko> Wyznacz(IEnumerable<Odczyt> odczyty, IModelSrodowiska srodowisko, DateTime terazUtc)
    {
        var u = Ustawienia;
        var najstarsze = terazUtc.AddMinutes(-(u.MaksWiekMin + u.OknoKorelacjiMin));
        var wynik = new List<Zjawisko>();

        foreach (var grupa in odczyty.Where(o => o.CzasUtc >= najstarsze && o.CzasUtc <= terazUtc.AddMinutes(5)).GroupBy(o => o.Typ))
        {
            var parametry = u.Parametry(grupa.Key);
            foreach (var lancuch in Koreluj(grupa.OrderBy(o => o.CzasUtc).ToList(), parametry))
            {
                if (Zbuduj(lancuch, parametry, srodowisko, terazUtc) is { } zjawisko) wynik.Add(zjawisko);
            }
        }
        return wynik.OrderBy(z => z.Odczyty[0].CzasUtc).ToList();
    }

    // ---------- 1. Korelacja ----------

    // Zachłannie: każde zgłoszenie (od najstarszego) dołącza do najlepiej pasującego łańcucha albo zaczyna nowy
    private List<List<Odczyt>> Koreluj(List<Odczyt> posortowane, ParametryTypu p)
    {
        var u = Ustawienia;
        var lancuchy = new List<List<Odczyt>>();
        foreach (var o in posortowane)
        {
            List<Odczyt>? najlepszy = null;
            double najlepszyWynik = double.MaxValue;
            foreach (var l in lancuchy)
            {
                var ostatnia = l[^1];
                double dtMin = (o.CzasUtc - ostatnia.CzasUtc).TotalMinutes;
                if (dtMin < 0 || dtMin > u.OknoKorelacjiMin) continue;

                double d = GeoRadar.OdlegloscM(ostatnia.Miejsce, o.Miejsce);
                if (d > u.MaksOdlegloscKorelacjiM) continue;

                if (d >= u.MinPrzesuniecieM)
                {
                    // Zapas 1,5× na niedokładny czas zgłoszenia; minimum 1 min, żeby nie dzielić przez zero
                    if (d / Math.Max(dtMin * 60, 60) > p.MaksPredkoscMs * 1.5) continue;
                    if (KursLancucha(l) is { } kurs &&
                        GeoRadar.RoznicaKatow(kurs, GeoRadar.Azymut(ostatnia.Miejsce, o.Miejsce)) > u.MaksRoznicaKursu) continue;
                }

                double ocena = d + dtMin * 30;   // bliżej w przestrzeni i w czasie = lepiej
                if (ocena < najlepszyWynik)
                {
                    najlepszyWynik = ocena;
                    najlepszy = l;
                }
            }
            if (najlepszy is null) lancuchy.Add([o]);
            else najlepszy.Add(o);
        }
        return lancuchy;
    }

    private double? KursLancucha(List<Odczyt> l) =>
        l.Count >= 2 && GeoRadar.OdlegloscM(l[0].Miejsce, l[^1].Miejsce) >= Ustawienia.MinPrzesuniecieM
            ? GeoRadar.Azymut(l[0].Miejsce, l[^1].Miejsce)
            : null;

    // ---------- 2–4. Kinematyka, otoczenie, prognoza ----------

    private Zjawisko? Zbuduj(List<Odczyt> l, ParametryTypu p, IModelSrodowiska srodowisko, DateTime teraz)
    {
        var u = Ustawienia;
        var ostatnia = l[^1];
        if (l.Count < 2 || (teraz - ostatnia.CzasUtc).TotalMinutes > u.MaksWiekMin) return null;

        // Regresja liniowa położenia w czasie (dla 2 zgłoszeń = przesunięcie / różnica czasu)
        var uklad = new Uklad(l[0].Miejsce);
        var t = l.Select(o => (o.CzasUtc - l[0].CzasUtc).TotalSeconds).ToArray();
        var xy = l.Select(o => uklad.DoXy(o.Miejsce)).ToArray();
        double rozpietoscS = t.Max() - t.Min();
        if (rozpietoscS < 60) return null;   // zgłoszenia z tej samej chwili nie mówią nic o ruchu

        double tSr = t.Average();
        var srodek = new Xy(xy.Average(v => v.X), xy.Average(v => v.Y));
        double stt = t.Sum(x => (x - tSr) * (x - tSr));
        var vObs = new Xy(
            Enumerable.Range(0, l.Count).Sum(i => (t[i] - tSr) * (xy[i].X - srodek.X)) / stt,
            Enumerable.Range(0, l.Count).Sum(i => (t[i] - tSr) * (xy[i].Y - srodek.Y)) / stt);
        double przesuniecie = vObs.Dlugosc * rozpietoscS;
        if (przesuniecie < u.MinPrzesuniecieM) return null;   // stoi w miejscu – zwykła strefa, nie ruch

        double rms = l.Count < 3 ? 0 : Math.Sqrt(Enumerable.Range(0, l.Count)
            .Average(i => Math.Pow((xy[i] - (srodek + vObs * (t[i] - tSr))).Dlugosc, 2)));
        var pOstatnia = srodek + vObs * (t[^1] - tSr);
        var gdzie = uklad.DoGeo(pOstatnia);

        // Otoczenie: wiatr niesie (ułamek prędkości wiatru), teren ciągnie w dół (woda, ciężki gaz) albo w górę (ogień)
        var wiatr = srodowisko.Wiatr(gdzie);
        var spadek = srodowisko.Spadek(gdzie);
        var vWiatr = Xy.ZAzymutu(wiatr.KierunekDo, wiatr.PredkoscMs * p.WplywWiatru);
        var vSpadek = spadek.Nachylenie <= 0 || p.WplywSpadku == 0
            ? default
            : Xy.ZAzymutu(p.WplywSpadku > 0 ? spadek.AzymutWDol : (spadek.AzymutWDol + 180) % 360,
                Math.Min(Math.Abs(p.WplywSpadku) * spadek.Nachylenie, p.MaksPredkoscMs));
        var vOtoczenie = vWiatr + vSpadek;
        bool otoczenieDziala = vOtoczenie.Dlugosc >= 0.05;

        // Zgłoszenia ważą tym więcej, im jest ich więcej
        double wagaObs = l.Count switch { 2 => 0.6, 3 => 0.7, _ => 0.8 };
        var v = otoczenieDziala ? vObs * wagaObs + vOtoczenie * (1 - wagaObs) : vObs;
        double azymut = v.Dlugosc >= 0.1 * vObs.Dlugosc ? v.Azymut : vObs.Azymut;   // wektory się znoszą → ufamy zgłoszeniom
        double predkosc = Math.Clamp(v.Dlugosc, 0.1, p.MaksPredkoscMs);

        // Niepewność → szerszy stożek: niezgodność z otoczeniem, mało zgłoszeń, brak pomiaru wiatru, rozrzut położeń
        double niezgodnosc = otoczenieDziala ? GeoRadar.RoznicaKatow(vObs.Azymut, vOtoczenie.Azymut) : 0;
        double rozrzutLiniowy = l.Count < 3 ? 0 : rms / Math.Max(przesuniecie, 1);
        double dodatkowyKat = Math.Min(10, 0.15 * niezgodnosc)
                              + (l.Count == 2 ? 3 : 0)
                              + (wiatr.Domyslny && p.WplywWiatru > 0 ? 4 : 0)
                              + Math.Min(6, rozrzutLiniowy * 40);

        // Czoło "teraz": od ostatniego zgłoszenia zjawisko poszło dalej
        double ekstrapolacjaS = Math.Clamp((teraz - ostatnia.CzasUtc).TotalSeconds, 0, u.MaksEkstrapolacjaMin * 60);
        var kierunek = Xy.ZAzymutu(azymut, 1);
        var czolo = pOstatnia + kierunek * (predkosc * ekstrapolacjaS);

        var stozki = new List<StozekPredykcji>(u.HoryzontyMin.Length);
        for (int i = 0; i < u.HoryzontyMin.Length; i++)
        {
            int minuty = u.HoryzontyMin[i];
            double polKat = Math.Min(u.MaksPolKat, u.PolKatyStopnie[Math.Min(i, u.PolKatyStopnie.Length - 1)] + dodatkowyKat);
            double zasieg = predkosc * minuty * 60 * u.WspolczynnikBezpieczenstwa;
            var srodekCzola = czolo + kierunek * zasieg;
            double promienCzola = p.PromienM + zasieg * Math.Tan(polKat * Math.PI / 180);
            var obrys = GeoRadar.Otoczka([.. Kolo(czolo, p.PromienM), .. Kolo(srodekCzola, promienCzola)])
                .Select(uklad.DoGeo).ToList();
            stozki.Add(new StozekPredykcji(minuty, obrys, uklad.DoGeo(srodekCzola), promienCzola, polKat));
        }

        double pewnosc = Math.Clamp(0.35 + 0.12 * (l.Count - 2) + 0.2 * (1 - niezgodnosc / 180)
                                    + (wiatr.Domyslny ? 0 : 0.1) - Math.Min(0.2, rozrzutLiniowy), 0.15, 0.95);

        var uzasadnienie = new List<string>
        {
            Tekst($"Połączono {l.Count} {Zgloszenia(l.Count)} z {rozpietoscS / 60:0} min, odcinek {Metry(GeoRadar.OdlegloscM(l[0].Miejsce, ostatnia.Miejsce))}."),
            Tekst($"Ruch ze zgłoszeń: {vObs.Dlugosc:0.0} m/s ({vObs.Dlugosc * 3.6:0.0} km/h), kierunek {GeoRadar.Kierunek(vObs.Azymut)}")
        };
        if (p.WplywWiatru > 0)
            uzasadnienie.Add(Tekst($"Wiatr {wiatr.PredkoscMs:0.0} m/s{(wiatr.Domyslny ? " (wartość domyślna – brak pomiaru)" : "")} znosi zjawisko: wieje z kierunku {GeoRadar.Kierunek(wiatr.KierunekZ)}"));
        if (p.WplywSpadku != 0 && spadek.Nachylenie >= 0.002)
            uzasadnienie.Add(Tekst($"Spadek terenu {spadek.Nachylenie * 100:0.0}% ({(p.WplywSpadku > 0 ? "spływa w dół stoku" : "ogień szybciej idzie pod górę")}), w dół: {GeoRadar.Kierunek(spadek.AzymutWDol)}"));
        uzasadnienie.Add(Tekst($"Prognoza: {predkosc:0.0} m/s ({predkosc * 3.6:0.0} km/h), korekta kursu {Korekta(vObs.Azymut, azymut)}, kierunek {GeoRadar.Kierunek(azymut)}"));

        return new Zjawisko($"{l[0].Typ}-{l[0].Id}", l[0].Typ, l, uklad.DoGeo(czolo), azymut, predkosc, vObs.Azymut, vObs.Dlugosc,
            p.PromienM, pewnosc, wiatr, spadek, stozki, uzasadnienie, teraz);
    }

    // ---------- Geofencing ----------

    // null = punkt poza wszystkimi stożkami zjawiska (nie wysyłamy alertu)
    public OcenaPunktu? Ocen(Zjawisko z, GeoPunkt p)
    {
        if (!GeoRadar.WWielokacie(p, z.Najwiekszy.Obrys)) return null;

        int indeks = 0;
        while (indeks < z.Stozki.Count - 1 && !GeoRadar.WWielokacie(p, z.Stozki[indeks].Obrys)) indeks++;
        var stozek = z.Stozki[indeks];
        int poprzedni = indeks == 0 ? 0 : z.Stozki[indeks - 1].Minuty;

        // Czas dotarcia: pierwsza chwila, gdy rosnące koło czoła (środek i promień liniowo w czasie) obejmie punkt.
        // Otoczka dwóch kół = suma kół pośrednich, więc dla punktu w stożku taka chwila zawsze istnieje.
        var uklad = new Uklad(z.Pozycja);
        var cel = uklad.DoXy(p);
        var kierunek = Xy.ZAzymutu(z.Azymut, 1);
        double tanKat = Math.Tan(stozek.PolKat * Math.PI / 180);
        double predkosc = z.PredkoscMs * Ustawienia.WspolczynnikBezpieczenstwa;
        int minuty = stozek.Minuty;
        for (double s = 0; s <= stozek.Minuty * 60; s += 15)
        {
            double zasieg = predkosc * s;
            if ((cel - kierunek * zasieg).Dlugosc <= z.PromienM + zasieg * tanKat)
            {
                minuty = (int)Math.Ceiling(s / 60);
                break;
            }
        }
        if (minuty > 0) minuty = Math.Max(minuty, poprzedni);   // poza mniejszym stożkiem = nie wcześniej niż jego horyzont

        // Uciekamy w poprzek kierunku ruchu, na tę stronę osi, po której już stoisz
        double strona = kierunek.X * cel.Y - kierunek.Y * cel.X;
        double ucieczka = (z.Azymut + (strona < 0 ? 90 : 270)) % 360;
        double wyjscie = 0;
        while (wyjscie < 10_000 && GeoRadar.WWielokacie(GeoRadar.Przesun(p, ucieczka, wyjscie), z.Najwiekszy.Obrys)) wyjscie += 25;

        return new OcenaPunktu(z, minuty, stozek.Minuty, ucieczka, wyjscie);
    }

    // Najpilniejsze zagrożenie dla punktu (najkrótszy czas dotarcia)
    public OcenaPunktu? OcenNajpilniejsze(IEnumerable<Zjawisko> zjawiska, GeoPunkt p) =>
        zjawiska.Select(z => Ocen(z, p)).OfType<OcenaPunktu>()
            .OrderBy(o => o.MinutyDoDotarcia).ThenByDescending(o => o.Zjawisko.Pewnosc).FirstOrDefault();

    // ---------- Pomocnicze ----------

    private static IEnumerable<Xy> Kolo(Xy srodek, double promien)
    {
        for (int i = 0; i < WierzcholkiKola; i++)
            yield return srodek + Xy.ZAzymutu(i * 360.0 / WierzcholkiKola, promien);
    }

    private static string Korekta(double z, double na)
    {
        double d = ((na - z) % 360 + 540) % 360 - 180;   // -180..180, dodatnia = w prawo
        return Math.Abs(d) < 1 ? "brak" : Tekst($"{(d > 0 ? "+" : "−")}{Math.Abs(d):0}°");
    }

    private static string Zgloszenia(int n) => n % 10 is >= 2 and <= 4 && n % 100 is < 12 or > 14 ? "zgłoszenia" : "zgłoszeń";

    private static string Metry(double m) => m < 1000 ? Tekst($"{m:0} m") : Tekst($"{m / 1000:0.0} km");

    private static string Tekst(FormattableString f) => f.ToString(Pl);
}
