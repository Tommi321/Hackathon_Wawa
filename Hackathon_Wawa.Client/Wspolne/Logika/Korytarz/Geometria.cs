using Tarcza.Wspolne.Modele;

namespace Tarcza.Wspolne.Logika.Korytarz;

// Geometria płaska do stref i omijania przeszkód. Wszystko liczymy w lokalnym układzie
// w metrach (UkladLokalny) – w skali miasta błąd rzutu to ułamek procenta.
// Odpowiednik potrzebnych funkcji Turf.js (booleanPointInPolygon, lineIntersect, buffer),
// ale w C#, więc działa offline i bez dodatkowej biblioteki JS.

public readonly record struct Wektor(double X, double Y)
{
    public static Wektor operator +(Wektor a, Wektor b) => new(a.X + b.X, a.Y + b.Y);
    public static Wektor operator -(Wektor a, Wektor b) => new(a.X - b.X, a.Y - b.Y);
    public static Wektor operator *(Wektor a, double k) => new(a.X * k, a.Y * k);

    public double Dlugosc => Math.Sqrt(X * X + Y * Y);

    public static double Skalarny(Wektor a, Wektor b) => a.X * b.X + a.Y * b.Y;

    public static double Wektorowy(Wektor a, Wektor b) => a.X * b.Y - a.Y * b.X;
}

public readonly record struct Obwiednia(double MinX, double MinY, double MaxX, double MaxY)
{
    public static Obwiednia Z(IReadOnlyList<Wektor> punkty)
    {
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var p in punkty)
        {
            if (p.X < minX) minX = p.X;
            if (p.Y < minY) minY = p.Y;
            if (p.X > maxX) maxX = p.X;
            if (p.Y > maxY) maxY = p.Y;
        }
        return new(minX, minY, maxX, maxY);
    }

    public static Obwiednia Odcinka(Wektor a, Wektor b) =>
        new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));

    public bool Zawiera(Wektor p) => p.X >= MinX && p.X <= MaxX && p.Y >= MinY && p.Y <= MaxY;

    public bool Przecina(Obwiednia o) => o.MinX <= MaxX && o.MaxX >= MinX && o.MinY <= MaxY && o.MaxY >= MinY;
}

// Rzut równoodległościowy wokół punktu odniesienia: X = wschód [m], Y = północ [m]
public sealed class UkladLokalny(PunktGeo srodek)
{
    private const double R = 6_371_000;
    private const double Rad = Math.PI / 180;
    private readonly double cosLat = Math.Cos(srodek.Lat * Rad);

    public PunktGeo Srodek { get; } = srodek;

    public Wektor DoXY(PunktGeo p) =>
        new((p.Lng - Srodek.Lng) * Rad * R * cosLat, (p.Lat - Srodek.Lat) * Rad * R);

    public PunktGeo DoGeo(Wektor v) =>
        new(Srodek.Lat + v.Y / R / Rad, Srodek.Lng + v.X / (R * cosLat) / Rad);

    public Wektor[] DoXY(IReadOnlyList<PunktGeo> punkty)
    {
        var wynik = new Wektor[punkty.Count];
        for (int i = 0; i < punkty.Count; i++) wynik[i] = DoXY(punkty[i]);
        return wynik;
    }
}

public static class Geometria
{
    private const double Eps = 1e-9;

    // Ray casting: czy punkt leży wewnątrz wielokąta (pierwszy wierzchołek nie jest powtórzony na końcu)
    public static bool WWielokacie(Wektor p, IReadOnlyList<Wektor> w)
    {
        bool wewnatrz = false;
        for (int i = 0, j = w.Count - 1; i < w.Count; j = i++)
        {
            var a = w[i];
            var b = w[j];
            if ((a.Y > p.Y) != (b.Y > p.Y) &&
                p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X)
                wewnatrz = !wewnatrz;
        }
        return wewnatrz;
    }

    private static double Orientacja(Wektor a, Wektor b, Wektor c) =>
        (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);

    private static bool NaOdcinku(Wektor a, Wektor b, Wektor p) =>
        p.X >= Math.Min(a.X, b.X) - Eps && p.X <= Math.Max(a.X, b.X) + Eps &&
        p.Y >= Math.Min(a.Y, b.Y) - Eps && p.Y <= Math.Max(a.Y, b.Y) + Eps;

    // Czy odcinki AB i CD mają wspólny punkt (także styczność)
    public static bool OdcinkiPrzecinaja(Wektor a, Wektor b, Wektor c, Wektor d)
    {
        double d1 = Orientacja(c, d, a), d2 = Orientacja(c, d, b);
        double d3 = Orientacja(a, b, c), d4 = Orientacja(a, b, d);
        if (((d1 > Eps && d2 < -Eps) || (d1 < -Eps && d2 > Eps)) &&
            ((d3 > Eps && d4 < -Eps) || (d3 < -Eps && d4 > Eps)))
            return true;
        return (Math.Abs(d1) <= Eps && NaOdcinku(c, d, a)) ||
               (Math.Abs(d2) <= Eps && NaOdcinku(c, d, b)) ||
               (Math.Abs(d3) <= Eps && NaOdcinku(a, b, c)) ||
               (Math.Abs(d4) <= Eps && NaOdcinku(a, b, d));
    }

    // Czy odcinek wchodzi do wnętrza wielokąta (koniec w środku albo przecięcie krawędzi)
    public static bool OdcinekPrzecinaWielokat(Wektor a, Wektor b, IReadOnlyList<Wektor> w)
    {
        if (WWielokacie(a, w) || WWielokacie(b, w)) return true;
        for (int i = 0, j = w.Count - 1; i < w.Count; j = i++)
            if (OdcinkiPrzecinaja(a, b, w[j], w[i])) return true;
        return false;
    }

    public static double OdlegloscOdOdcinka(Wektor p, Wektor a, Wektor b)
    {
        var ab = b - a;
        double dl2 = Wektor.Skalarny(ab, ab);
        if (dl2 < Eps) return (p - a).Dlugosc;
        double t = Math.Clamp(Wektor.Skalarny(p - a, ab) / dl2, 0, 1);
        return (p - (a + ab * t)).Dlugosc;
    }

    // Pole ze znakiem: > 0 = wierzchołki przeciwnie do ruchu wskazówek zegara
    public static double PoleZeZnakiem(IReadOnlyList<Wektor> w)
    {
        double s = 0;
        for (int i = 0, j = w.Count - 1; i < w.Count; j = i++)
            s += Wektor.Wektorowy(w[j], w[i]);
        return s / 2;
    }

    // ---------- Na współrzędnych geograficznych ----------

    public static double DlugoscM(IReadOnlyList<PunktGeo> lamana)
    {
        double suma = 0;
        for (int i = 1; i < lamana.Count; i++)
            suma += Geo.OdlegloscM(lamana[i - 1].Lat, lamana[i - 1].Lng, lamana[i].Lat, lamana[i].Lng);
        return suma;
    }

    // Odległość punktu od trasy i indeks najbliższego odcinka (do wykrywania zejścia z trasy)
    public static (double OdlegloscM, int Odcinek) OdTrasy(PunktGeo p, IReadOnlyList<PunktGeo> trasa)
    {
        if (trasa.Count == 0) return (double.MaxValue, -1);
        if (trasa.Count == 1) return (Geo.OdlegloscM(p.Lat, p.Lng, trasa[0].Lat, trasa[0].Lng), 0);

        var uklad = new UkladLokalny(p);
        var zero = new Wektor(0, 0);
        double najmniej = double.MaxValue;
        int indeks = 0;
        var poprzedni = uklad.DoXY(trasa[0]);
        for (int i = 1; i < trasa.Count; i++)
        {
            var biezacy = uklad.DoXY(trasa[i]);
            double d = OdlegloscOdOdcinka(zero, poprzedni, biezacy);
            if (d < najmniej)
            {
                najmniej = d;
                indeks = i - 1;
            }
            poprzedni = biezacy;
        }
        return (najmniej, indeks);
    }

    // Część trasy, która jest jeszcze przed nami (od punktu p dalej)
    public static List<PunktGeo> ResztaTrasy(PunktGeo p, IReadOnlyList<PunktGeo> trasa)
    {
        var (_, odcinek) = OdTrasy(p, trasa);
        if (odcinek < 0) return new();
        var reszta = new List<PunktGeo>(trasa.Count - odcinek) { p };
        for (int i = odcinek + 1; i < trasa.Count; i++) reszta.Add(trasa[i]);
        return reszta;
    }
}

// Nazwy kierunków do opisów stref i wskazówek offline
public static class Kierunki
{
    private static readonly string[] Pelne =
        ["północ", "północny wschód", "wschód", "południowy wschód", "południe", "południowy zachód", "zachód", "północny zachód"];

    private static readonly string[] Krotkie =
        ["płn.", "płn.-wsch.", "wsch.", "płd.-wsch.", "płd.", "płd.-zach.", "zach.", "płn.-zach."];

    private static int Indeks(double stopnie) => (int)Math.Round(((stopnie % 360) + 360) % 360 / 45) % 8;

    public static string Pelny(double stopnie) => Pelne[Indeks(stopnie)];

    public static string Krotki(double stopnie) => Krotkie[Indeks(stopnie)];
}
