using Tarcza.Wspolne.Modele;

namespace Tarcza.Wspolne.Logika.Korytarz;

// Strefy przeliczone raz do lokalnego układu w metrach – szybkie testy "czy punkt / trasa
// wchodzi w strefę" dla wyboru celu, sprawdzania trasy i grafu omijania.
public sealed class MapaStref
{
    public UkladLokalny Uklad { get; }

    public IReadOnlyList<Przeszkoda> Przeszkody { get; }

    public MapaStref(PunktGeo srodek, IReadOnlyList<StrefaRazenia> strefy)
    {
        Uklad = new UkladLokalny(srodek);
        Przeszkody = strefy.Where(s => s.Obrys.Count >= 3).Select(s => new Przeszkoda(s, Uklad)).ToList();
    }

    public IEnumerable<StrefaRazenia> Zawierajace(PunktGeo p)
    {
        var v = Uklad.DoXY(p);
        return Przeszkody.Where(o => o.Zawiera(v)).Select(o => o.Strefa);
    }

    public bool WStrefie(PunktGeo p) => Zawierajace(p).Any();

    // Strefy, przez które przechodzi łamana (trasa)
    public List<StrefaRazenia> Przecinane(IReadOnlyList<PunktGeo> lamana)
    {
        var punkty = Uklad.DoXY(lamana);
        var wynik = new List<StrefaRazenia>();
        foreach (var o in Przeszkody)
        {
            if (punkty.Length == 1 ? o.Zawiera(punkty[0]) : Enumerable.Range(1, punkty.Length - 1).Any(i => o.Przecina(punkty[i - 1], punkty[i])))
                wynik.Add(o.Strefa);
        }
        return wynik;
    }
}

public sealed class Przeszkoda
{
    public StrefaRazenia Strefa { get; }

    public Wektor[] Obrys { get; }

    public Wektor Zrodlo { get; }

    public Obwiednia Obwiednia { get; }

    public Przeszkoda(StrefaRazenia strefa, UkladLokalny uklad)
    {
        Strefa = strefa;
        Obrys = uklad.DoXY(strefa.Obrys);
        Zrodlo = uklad.DoXY(strefa.Zrodlo);
        Obwiednia = Obwiednia.Z(Obrys);
    }

    public bool Zawiera(Wektor p) => Obwiednia.Zawiera(p) && Geometria.WWielokacie(p, Obrys);

    public bool Przecina(Wektor a, Wektor b) =>
        Obwiednia.Przecina(Obwiednia.Odcinka(a, b)) && Geometria.OdcinekPrzecinaWielokat(a, b, Obrys);
}
