namespace Hackathon_Wawa.Shared.Radar;

// Punkt na mapie (WGS84). Wspólny dla przeglądarki (offline) i serwera.
public readonly record struct GeoPunkt(double Lat, double Lng);

// Wektor w metrach w lokalnym układzie płaskim: X – na wschód, Y – na północ.
internal readonly record struct Xy(double X, double Y)
{
    public static Xy operator +(Xy a, Xy b) => new(a.X + b.X, a.Y + b.Y);
    public static Xy operator -(Xy a, Xy b) => new(a.X - b.X, a.Y - b.Y);
    public static Xy operator *(Xy a, double k) => new(a.X * k, a.Y * k);

    public double Dlugosc => Math.Sqrt(X * X + Y * Y);

    // 0° = północ, 90° = wschód
    public double Azymut => (Math.Atan2(X, Y) * 180 / Math.PI + 360) % 360;

    public static Xy ZAzymutu(double azymut, double dlugosc)
    {
        double r = azymut * Math.PI / 180;
        return new(Math.Sin(r) * dlugosc, Math.Cos(r) * dlugosc);
    }
}

// Rzut równoodległościowy wokół punktu – wystarczająco dokładny w skali miasta (błąd < 0,5% na 10 km).
internal sealed class Uklad(GeoPunkt srodek)
{
    private const double MetryNaStopien = 111_320;
    private readonly double kx = MetryNaStopien * Math.Cos(srodek.Lat * Math.PI / 180);

    public Xy DoXy(GeoPunkt p) => new((p.Lng - srodek.Lng) * kx, (p.Lat - srodek.Lat) * MetryNaStopien);

    public GeoPunkt DoGeo(Xy v) => new(srodek.Lat + v.Y / MetryNaStopien, srodek.Lng + v.X / kx);
}

public static class GeoRadar
{
    private const double PromienZiemi = 6_371_000;
    private const double Rad = Math.PI / 180;

    // Odległość po powierzchni Ziemi (wzór haversine)
    public static double OdlegloscM(GeoPunkt a, GeoPunkt b)
    {
        double dLat = (b.Lat - a.Lat) * Rad, dLng = (b.Lng - a.Lng) * Rad;
        double h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                   Math.Cos(a.Lat * Rad) * Math.Cos(b.Lat * Rad) * Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        return PromienZiemi * 2 * Math.Atan2(Math.Sqrt(h), Math.Sqrt(1 - h));
    }

    // Azymut początkowy z a do b (0° = północ, zgodnie z ruchem wskazówek zegara)
    public static double Azymut(GeoPunkt a, GeoPunkt b)
    {
        double f1 = a.Lat * Rad, f2 = b.Lat * Rad, dl = (b.Lng - a.Lng) * Rad;
        double y = Math.Sin(dl) * Math.Cos(f2);
        double x = Math.Cos(f1) * Math.Sin(f2) - Math.Sin(f1) * Math.Cos(f2) * Math.Cos(dl);
        return (Math.Atan2(y, x) / Rad + 360) % 360;
    }

    // Punkt odległy o metry w kierunku azymutu
    public static GeoPunkt Przesun(GeoPunkt p, double azymut, double metry)
    {
        double d = metry / PromienZiemi, t = azymut * Rad, f1 = p.Lat * Rad, l1 = p.Lng * Rad;
        double f2 = Math.Asin(Math.Sin(f1) * Math.Cos(d) + Math.Cos(f1) * Math.Sin(d) * Math.Cos(t));
        double l2 = l1 + Math.Atan2(Math.Sin(t) * Math.Sin(d) * Math.Cos(f1), Math.Cos(d) - Math.Sin(f1) * Math.Sin(f2));
        return new(f2 / Rad, l2 / Rad);
    }

    // Różnica dwóch kierunków w stopniach (0–180)
    public static double RoznicaKatow(double a, double b)
    {
        double d = Math.Abs(a - b) % 360;
        return d > 180 ? 360 - d : d;
    }

    private static readonly string[] Kierunki = ["płn.", "płn.-wsch.", "wsch.", "płd.-wsch.", "płd.", "płd.-zach.", "zach.", "płn.-zach."];

    // Kierunek słownie (8 stron świata, skrót), np. 45° → "płn.-wsch."
    public static string Kierunek(double azymut) => Kierunki[(int)Math.Round(((azymut % 360) + 360) % 360 / 45) % 8];

    // Czy punkt leży w wielokącie (promień w bok, parzystość przecięć)
    public static bool WWielokacie(GeoPunkt p, IReadOnlyList<GeoPunkt> obrys)
    {
        bool w = false;
        for (int i = 0, j = obrys.Count - 1; i < obrys.Count; j = i++)
        {
            GeoPunkt a = obrys[i], b = obrys[j];
            if ((a.Lat > p.Lat) != (b.Lat > p.Lat) &&
                p.Lng < (b.Lng - a.Lng) * (p.Lat - a.Lat) / (b.Lat - a.Lat) + a.Lng)
                w = !w;
        }
        return w;
    }

    // Otoczka wypukła (algorytm monotoniczny Andrew), wierzchołki przeciwnie do ruchu wskazówek zegara
    internal static List<Xy> Otoczka(List<Xy> punkty)
    {
        var p = punkty.OrderBy(v => v.X).ThenBy(v => v.Y).ToList();
        if (p.Count < 3) return p;

        static double Skret(Xy o, Xy a, Xy b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);

        var h = new Xy[2 * p.Count];
        int k = 0;
        for (int i = 0; i < p.Count; i++)
        {
            while (k >= 2 && Skret(h[k - 2], h[k - 1], p[i]) <= 0) k--;
            h[k++] = p[i];
        }
        for (int i = p.Count - 2, t = k + 1; i >= 0; i--)
        {
            while (k >= t && Skret(h[k - 2], h[k - 1], p[i]) <= 0) k--;
            h[k++] = p[i];
        }
        return h.Take(k - 1).ToList();
    }
}
