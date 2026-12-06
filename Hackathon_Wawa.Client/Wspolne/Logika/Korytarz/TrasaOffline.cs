using Tarcza.Wspolne.Modele;

namespace Tarcza.Wspolne.Logika.Korytarz;

// Wyznaczanie trasy BEZ internetu i bez danych o drogach: najkrótsza łamana ze startu do celu,
// która omija wielokąty stref. Graf widoczności + A*:
//   • węzły: start, cel oraz wypukłe wierzchołki stref odsunięte o kilkadziesiąt metrów na zewnątrz,
//   • krawędź istnieje, gdy odcinek między węzłami nie wchodzi do żadnej strefy,
//   • A* z heurystyką odległości w linii prostej, krawędzie sprawdzane leniwie (tylko gdy mogą poprawić wynik).
// Najkrótsza droga omijająca wielokąty "zahacza" wyłącznie o ich wypukłe wierzchołki, więc wklęsłe pomijamy.
//
// Wynik to kierunek marszu (w linii prostej), a nie trasa po ulicach – UI mówi o tym wprost.
public static class TrasaOffline
{
    public const double PredkoscPieszaMs = 1.3;

    // O tyle odsuwamy wierzchołki od strefy, żeby trasa jej nie dotykała
    private const double OdsuniecieM = 25;

    // Stoisz w strefie: marsz przez nią jest "droższy" – algorytm wybiera najkrótsze wyjście ze strefy
    private const double KaraWStrefie = 4;

    public sealed record Wynik(
        IReadOnlyList<PunktGeo> Punkty,
        double DystansM,
        IReadOnlyList<StrefaRazenia> StrefyStartu,
        IReadOnlyList<StrefaRazenia> StrefyCelu);

    public static Wynik? Wyznacz(PunktGeo start, PunktGeo cel, MapaStref mapa)
    {
        var uklad = mapa.Uklad;
        var s = uklad.DoXY(start);
        var c = uklad.DoXY(cel);
        var przeszkody = mapa.Przeszkody;

        // Strefy, w których stoisz / leży cel, nie mogą blokować pierwszego / ostatniego odcinka
        var startowe = przeszkody.Where(o => o.Zawiera(s)).ToHashSet();
        var celowe = przeszkody.Where(o => o.Zawiera(c)).ToHashSet();

        var wezly = new List<Wektor> { s, c };
        foreach (var o in przeszkody)
            foreach (var v in WierzcholkiOmijania(o))
                if (!przeszkody.Any(x => x.Zawiera(v)))
                    wezly.Add(v);

        bool Widoczne(int i, int j)
        {
            var a = wezly[i];
            var b = wezly[j];
            foreach (var o in przeszkody)
            {
                if ((i == 0 || j == 0) && startowe.Contains(o)) continue;
                if ((i == 1 || j == 1) && celowe.Contains(o)) continue;
                if (o.Przecina(a, b)) return false;
            }
            return true;
        }

        double Koszt(int i, int j)
        {
            double d = (wezly[i] - wezly[j]).Dlugosc;
            return (i == 0 || j == 0) && startowe.Count > 0 ? d * KaraWStrefie : d;
        }

        int n = wezly.Count;
        var g = new double[n];
        Array.Fill(g, double.PositiveInfinity);
        g[0] = 0;
        var poprzednik = new int[n];
        Array.Fill(poprzednik, -1);
        var zamkniete = new bool[n];
        var kolejka = new PriorityQueue<int, double>();
        kolejka.Enqueue(0, (c - s).Dlugosc);

        while (kolejka.TryDequeue(out var biezacy, out _))
        {
            if (zamkniete[biezacy]) continue;
            if (biezacy == 1) break;
            zamkniete[biezacy] = true;

            for (int v = 1; v < n; v++)
            {
                if (zamkniete[v] || v == biezacy) continue;
                double nowy = g[biezacy] + Koszt(biezacy, v);
                if (nowy >= g[v] || !Widoczne(biezacy, v)) continue;
                g[v] = nowy;
                poprzednik[v] = biezacy;
                kolejka.Enqueue(v, nowy + (c - wezly[v]).Dlugosc);
            }
        }

        if (double.IsPositiveInfinity(g[1])) return null;

        var sciezka = new List<PunktGeo>();
        for (int v = 1; v != -1; v = poprzednik[v]) sciezka.Add(uklad.DoGeo(wezly[v]));
        sciezka.Reverse();
        sciezka[0] = start;
        sciezka[^1] = cel;

        return new Wynik(sciezka, Geometria.DlugoscM(sciezka),
            startowe.Select(o => o.Strefa).ToList(), celowe.Select(o => o.Strefa).ToList());
    }

    // Wypukłe wierzchołki strefy, odsunięte od źródła zagrożenia (strefy są gwiaździste względem źródła)
    private static IEnumerable<Wektor> WierzcholkiOmijania(Przeszkoda o)
    {
        var w = o.Obrys;
        int n = w.Length;
        double orientacja = Math.Sign(Geometria.PoleZeZnakiem(w));
        for (int i = 0; i < n; i++)
        {
            var poprzedni = w[(i - 1 + n) % n];
            var aktualny = w[i];
            var nastepny = w[(i + 1) % n];
            if (Wektor.Wektorowy(aktualny - poprzedni, nastepny - aktualny) * orientacja < 0) continue;

            var kierunek = aktualny - o.Zrodlo;
            double dlugosc = kierunek.Dlugosc;
            if (dlugosc < 1e-6) continue;
            yield return o.Zrodlo + kierunek * ((dlugosc + OdsuniecieM) / dlugosc);
        }
    }
}

public static class WyborCelu
{
    // Najbliższe punkty wybranych typów, które NIE leżą w żadnej strefie (odległość w linii prostej)
    public static List<(PunktBezpieczny Punkt, double OdlegloscM)> Najblizsze(PunktGeo od, IEnumerable<PunktBezpieczny> punkty,
        ICollection<TypPunktu> typy, MapaStref? strefy, int ile) =>
        punkty.Where(p => typy.Contains(p.Typ))
            .Select(p => (Punkt: p, OdlegloscM: Geo.OdlegloscM(od.Lat, od.Lng, p.Lat, p.Lng)))
            .OrderBy(x => x.OdlegloscM)
            .Where(x => strefy is null || !strefy.WStrefie(new PunktGeo(x.Punkt.Lat, x.Punkt.Lng)))
            .Take(ile)
            .ToList();
}
