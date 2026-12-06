namespace Hackathon_Wawa.Api.Services.Routing;

// Valhalla ma limit SUMY obwodów exclude_polygons (publiczna instancja: 10 km), a smuga chemiczna
// potrafi mieć kilka kilometrów. Dlatego przed wysłaniem:
//   1. przycinamy każdą strefę do korytarza trasy (prostokąt start–cel + margines) – algorytm Sutherlanda–Hodgmana,
//   2. bierzemy strefy od najbliższej linii start–cel, dopóki mieści się w limicie obwodu.
// Strefy pominięte zwracamy w wyniku – klient i tak sprawdza gotową trasę ze wszystkimi strefami.
public static class ExclusionPlanner
{
    private const double MarginesKorytarzaM = 1500;

    public sealed record Plan(List<List<GeoPoint>> Pierscienie, int Pominiete);

    public static Plan Zaplanuj(GeoPoint start, GeoPoint cel, IReadOnlyList<IReadOnlyList<GeoPoint>> strefy, double maksObwodM)
    {
        double srodekLat = (start.Lat + cel.Lat) / 2;
        double mLat = MarginesKorytarzaM / 111_320.0;
        double mLng = MarginesKorytarzaM / (111_320.0 * Math.Cos(srodekLat * Math.PI / 180));
        var korytarz = (MinLat: Math.Min(start.Lat, cel.Lat) - mLat, MaxLat: Math.Max(start.Lat, cel.Lat) + mLat,
                        MinLng: Math.Min(start.Lng, cel.Lng) - mLng, MaxLng: Math.Max(start.Lng, cel.Lng) + mLng);

        var kandydaci = new List<(List<GeoPoint> Pierscien, double Obwod, double Odleglosc)>();
        foreach (var strefa in strefy)
        {
            var przycieta = Przytnij(strefa, korytarz.MinLat, korytarz.MaxLat, korytarz.MinLng, korytarz.MaxLng);
            if (przycieta.Count < 3)
            {
                continue;   // strefa poza korytarzem – nie ma wpływu na trasę
            }
            double srLat = przycieta.Average(p => p.Lat), srLng = przycieta.Average(p => p.Lng);
            kandydaci.Add((przycieta, Obwod(przycieta), OdlegloscOdOdcinkaM(new GeoPoint(srLat, srLng), start, cel)));
        }

        var wybrane = new List<List<GeoPoint>>();
        double suma = 0;
        int pominiete = 0;
        foreach (var k in kandydaci.OrderBy(k => k.Odleglosc))
        {
            if (suma + k.Obwod > maksObwodM)
            {
                pominiete++;
                continue;
            }
            suma += k.Obwod;
            var pierscien = new List<GeoPoint>(k.Pierscien) { k.Pierscien[0] };   // zamknięty pierścień
            wybrane.Add(pierscien);
        }
        return new Plan(wybrane, pominiete);
    }

    // Sutherland–Hodgman: wielokąt przycięty do prostokąta w stopniach
    private static List<GeoPoint> Przytnij(IReadOnlyList<GeoPoint> wielokat, double minLat, double maxLat, double minLng, double maxLng)
    {
        var wynik = wielokat.ToList();
        wynik = PrzytnijKrawedzia(wynik, p => p.Lng >= minLng, (a, b) => Przeciecie(a, b, minLng, pionowa: true));
        wynik = PrzytnijKrawedzia(wynik, p => p.Lng <= maxLng, (a, b) => Przeciecie(a, b, maxLng, pionowa: true));
        wynik = PrzytnijKrawedzia(wynik, p => p.Lat >= minLat, (a, b) => Przeciecie(a, b, minLat, pionowa: false));
        wynik = PrzytnijKrawedzia(wynik, p => p.Lat <= maxLat, (a, b) => Przeciecie(a, b, maxLat, pionowa: false));
        return wynik;
    }

    private static List<GeoPoint> PrzytnijKrawedzia(List<GeoPoint> wejscie, Func<GeoPoint, bool> wewnatrz,
        Func<GeoPoint, GeoPoint, GeoPoint> przeciecie)
    {
        var wyjscie = new List<GeoPoint>();
        if (wejscie.Count == 0) return wyjscie;
        var poprzedni = wejscie[^1];
        foreach (var biezacy in wejscie)
        {
            bool b = wewnatrz(biezacy), p = wewnatrz(poprzedni);
            if (b)
            {
                if (!p) wyjscie.Add(przeciecie(poprzedni, biezacy));
                wyjscie.Add(biezacy);
            }
            else if (p)
            {
                wyjscie.Add(przeciecie(poprzedni, biezacy));
            }
            poprzedni = biezacy;
        }
        return wyjscie;
    }

    private static GeoPoint Przeciecie(GeoPoint a, GeoPoint b, double wartosc, bool pionowa)
    {
        if (pionowa)
        {
            double t = (wartosc - a.Lng) / (b.Lng - a.Lng);
            return new GeoPoint(a.Lat + t * (b.Lat - a.Lat), wartosc);
        }
        double s = (wartosc - a.Lat) / (b.Lat - a.Lat);
        return new GeoPoint(wartosc, a.Lng + s * (b.Lng - a.Lng));
    }

    private static double Obwod(IReadOnlyList<GeoPoint> pierscien)
    {
        double suma = 0;
        for (int i = 0; i < pierscien.Count; i++)
            suma += OdlegloscM(pierscien[i], pierscien[(i + 1) % pierscien.Count]);
        return suma;
    }

    public static double OdlegloscM(GeoPoint a, GeoPoint b)
    {
        const double r = 6_371_000, rad = Math.PI / 180;
        double dLat = (b.Lat - a.Lat) * rad, dLng = (b.Lng - a.Lng) * rad;
        double h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                   Math.Cos(a.Lat * rad) * Math.Cos(b.Lat * rad) * Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        return r * 2 * Math.Atan2(Math.Sqrt(h), Math.Sqrt(1 - h));
    }

    // Strefa tuż przy starcie/celu: zwężamy ją względem środka, aż jej brzeg będzie co najmniej odstepM
    // od tych punktów. Trasa omija wtedy rdzeń strefy zamiast iść przez jej środek. null = nie da się.
    public static List<GeoPoint>? Zawez(IReadOnlyList<GeoPoint> pierscien, IReadOnlyList<GeoPoint> punkty, double odstepM)
    {
        double sLat = pierscien.Average(p => p.Lat), sLng = pierscien.Average(p => p.Lng);
        foreach (var skala in (double[])[0.75, 0.55, 0.35])
        {
            var mniejszy = pierscien.Select(p => new GeoPoint(sLat + (p.Lat - sLat) * skala, sLng + (p.Lng - sLng) * skala)).ToList();
            if (punkty.All(p => OdlegloscOdStrefyM(p, mniejszy) > odstepM)) return mniejszy;
        }
        return null;
    }

    // Odległość punktu od obrysu strefy w metrach (0, gdy punkt leży w środku)
    public static double OdlegloscOdStrefyM(GeoPoint p, IReadOnlyList<GeoPoint> pierscien)
    {
        bool wSrodku = false;
        double min = double.MaxValue;
        for (int i = 0, j = pierscien.Count - 1; i < pierscien.Count; j = i++)
        {
            GeoPoint a = pierscien[i], b = pierscien[j];
            if ((a.Lat > p.Lat) != (b.Lat > p.Lat) &&
                p.Lng < (b.Lng - a.Lng) * (p.Lat - a.Lat) / (b.Lat - a.Lat) + a.Lng)
                wSrodku = !wSrodku;
            min = Math.Min(min, OdlegloscOdOdcinkaM(p, a, b));
        }
        return wSrodku ? 0 : min;
    }

    // Odległość punktu od odcinka (płasko, w metrach)
    private static double OdlegloscOdOdcinkaM(GeoPoint p, GeoPoint a, GeoPoint b)
    {
        double kx = 111_320.0 * Math.Cos(a.Lat * Math.PI / 180), ky = 111_320.0;
        double px = (p.Lng - a.Lng) * kx, py = (p.Lat - a.Lat) * ky;
        double bx = (b.Lng - a.Lng) * kx, by = (b.Lat - a.Lat) * ky;
        double dl2 = bx * bx + by * by;
        double t = dl2 < 1e-9 ? 0 : Math.Clamp((px * bx + py * by) / dl2, 0, 1);
        double dx = px - t * bx, dy = py - t * by;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}
