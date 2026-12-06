using System.Globalization;
using Tarcza.Wspolne.Modele;

namespace Tarcza.Wspolne.Logika.Korytarz;

// Strefa rażenia (bufor) wokół zgłoszenia.
//
//  • Zagrożenia statyczne (wypadek, blokada, zalany wiadukt) – okrąg: promień zgłoszenia + margines.
//  • Pożar i wyciek chemiczny – smuga z wiatrem: okrąg wokół źródła + stożek wydłużony
//    w kierunku, w którym wieje wiatr. Im silniejszy wiatr, tym dłuższy i węższy stożek.
//      r(φ) = r0 + (L − r0) · cos(φ/θ · π/2)   dla φ < θ   (φ – kąt od osi wiatru)
//      r(φ) = r0                                dla φ ≥ θ
//    L = r0 + k · v (z limitem),  θ = θmax − z · v (nie mniej niż θmin)
//  • Brak danych o wietrze → okrąg o pełnym zasięgu (zachowawczo, we wszystkich kierunkach).
//  • Cisza (< 0,5 m/s) → większy okrąg: chmura zalega wokół źródła.
//
// To model orientacyjny (heurystyka do omijania), NIE symulacja dyspersji typu ALOHA.
// Parametry trzeba skalibrować ze służbami (np. tabele ERG / PSP).
public static class StrefyRazenia
{
    public sealed record Parametry(
        double PromienMinM,       // minimalny promień wokół źródła
        double MarginesM,         // zapas bezpieczeństwa doliczany do promienia
        double WydluzenieNaMs,    // k: o ile metrów wydłuża się smuga na każdy 1 m/s wiatru (0 = bez wiatru)
        double ZasiegMaksM,       // limit długości smugi
        double KatMaks,           // θ przy słabym wietrze (połowa rozwarcia stożka, stopnie)
        double KatMin,            // θ przy silnym wietrze
        double ZwezenieNaMs,      // z: o ile stopni węższy stożek na każdy 1 m/s
        double ZalozonyWiatrMs);  // wiatr przyjmowany, gdy brak danych (strefa zachowawcza)

    public static Parametry? Dla(RodzajZagrozenia rodzaj) => rodzaj switch
    {
        RodzajZagrozenia.Statyczne => new(60, 30, 0, 0, 0, 0, 0, 0),
        RodzajZagrozenia.Zalanie => new(120, 40, 0, 0, 0, 0, 0, 0),
        RodzajZagrozenia.Pozar => new(150, 50, 90, 1500, 35, 15, 2, 5),
        RodzajZagrozenia.Chemiczne => new(300, 50, 220, 3500, 40, 15, 2.5, 5),
        _ => null
    };

    // Rodzaj z kategorii; gdy kategoria go nie podaje – rozpoznanie po nazwie
    public static RodzajZagrozenia RodzajDla(Kategoria k)
    {
        if (k.PunktPomocy) return RodzajZagrozenia.Brak;
        if (k.Zagrozenie != RodzajZagrozenia.Nieokreslone) return k.Zagrozenie;

        var n = k.Nazwa.ToLowerInvariant();
        if (Zawiera(n, "chem", "gaz", "wyciek", "toksy", "skażen")) return RodzajZagrozenia.Chemiczne;
        if (Zawiera(n, "pożar", "pozar", "ogień", "dym")) return RodzajZagrozenia.Pozar;
        if (Zawiera(n, "zalan", "podtop", "powódź", "powodz", "wiadukt")) return RodzajZagrozenia.Zalanie;
        if (Zawiera(n, "wypad", "zawal", "blokad", "zablok", "utrudn", "drzew", "wybuch")) return RodzajZagrozenia.Statyczne;
        return RodzajZagrozenia.Brak;
    }

    private static bool Zawiera(string tekst, params string[] fragmenty) => fragmenty.Any(tekst.Contains);

    public static StrefaRazenia? Wyznacz(string id, int? zgloszenieId, Kategoria kategoria, PunktGeo zrodlo,
        double promienZgloszeniaM, bool potwierdzona, Wiatr? wiatr)
    {
        var rodzaj = RodzajDla(kategoria);
        if (Dla(rodzaj) is not { } p) return null;

        double r0 = Math.Max(p.PromienMinM, promienZgloszeniaM) + p.MarginesM;
        StrefaRazenia Okrag(double promien, bool zWiatrem, bool wiatrNieznany, string opis) =>
            new(id, zgloszenieId, kategoria.Nazwa, kategoria.Ikona, rodzaj, zrodlo,
                Obrys(zrodlo, promien, 0, 0, 0, zWiatrem ? 64 : 36), zWiatrem, wiatrNieznany, potwierdzona, promien, opis);

        if (p.WydluzenieNaMs <= 0)
            return Okrag(r0, false, false, $"Bufor {Metry(r0)} wokół miejsca zdarzenia.");

        if (wiatr is null)
        {
            double pelny = Math.Min(r0 + p.WydluzenieNaMs * p.ZalozonyWiatrMs, p.ZasiegMaksM);
            return Okrag(pelny, true, true,
                $"Brak aktualnych danych o wietrze – strefa zachowawcza {Metry(pelny)} we wszystkich kierunkach.");
        }

        double v = wiatr.PredkoscEfektywnaMs;
        if (v < 0.5)
        {
            double cisza = r0 * 1.3;
            return Okrag(cisza, true, false, $"Cisza – chmura może zalegać wokół źródła ({Metry(cisza)}).");
        }

        double dlugosc = Math.Clamp(r0 + p.WydluzenieNaMs * v, r0, p.ZasiegMaksM);
        double kat = Math.Clamp(p.KatMaks - p.ZwezenieNaMs * v, p.KatMin, p.KatMaks);
        var obrys = Obrys(zrodlo, r0, dlugosc, kat, wiatr.KierunekDo, 64);
        string opis = $"Smuga z wiatrem: {Metry(dlugosc)} na {Kierunki.Krotki(wiatr.KierunekDo)} " +
                      $"(wiatr {wiatr.PredkoscMs.ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',')} m/s z {Kierunki.Krotki(wiatr.KierunekZ)}).";
        return new(id, zgloszenieId, kategoria.Nazwa, kategoria.Ikona, rodzaj, zrodlo, obrys, true, false, potwierdzona, dlugosc, opis);
    }

    // Wielokąt gwiaździsty wokół źródła. dlugosc = 0 → okrąg o promieniu r0.
    // Pierwszy wierzchołek leży na osi wiatru, więc czubek smugi jest zawsze w obrysie.
    private static List<PunktGeo> Obrys(PunktGeo zrodlo, double r0, double dlugosc, double kat, double kierunekDo, int wierzcholki)
    {
        var obrys = new List<PunktGeo>(wierzcholki);
        for (int i = 0; i < wierzcholki; i++)
        {
            double namiar = (kierunekDo + i * 360.0 / wierzcholki) % 360;
            double r = r0;
            if (dlugosc > r0)
            {
                double phi = Geo.RoznicaKatow(namiar, kierunekDo);
                if (phi < kat) r = r0 + (dlugosc - r0) * Math.Cos(phi / kat * Math.PI / 2);
            }
            var (lat, lng) = Geo.Przesun(zrodlo.Lat, zrodlo.Lng, namiar, r);
            obrys.Add(new PunktGeo(lat, lng));
        }
        return obrys;
    }

    private static string Metry(double m) =>
        m < 1000 ? $"{Math.Round(m / 10) * 10:0} m" : $"{(m / 1000).ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',')} km";
}
