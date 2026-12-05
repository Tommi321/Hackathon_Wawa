namespace Tarcza.Wspolne.Logika;

public static class Geo
{
    private const double PromienZiemiM = 6_371_000;

    // Odległość w metrach między dwoma punktami (wzór haversine)
    public static double OdlegloscM(double lat1, double lng1, double lat2, double lng2)
    {
        double dLat = DoRadianow(lat2 - lat1);
        double dLng = DoRadianow(lng2 - lng1);
        double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                 + Math.Cos(DoRadianow(lat1)) * Math.Cos(DoRadianow(lat2))
                 * Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        return PromienZiemiM * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    // Kierunek z punktu 1 do punktu 2 w stopniach (0 = północ, 90 = wschód)
    public static double KierunekStopnie(double lat1, double lng1, double lat2, double lng2)
    {
        double f1 = DoRadianow(lat1), f2 = DoRadianow(lat2);
        double dl = DoRadianow(lng2 - lng1);
        double y = Math.Sin(dl) * Math.Cos(f2);
        double x = Math.Cos(f1) * Math.Sin(f2) - Math.Sin(f1) * Math.Cos(f2) * Math.Cos(dl);
        return (Math.Atan2(y, x) * 180 / Math.PI + 360) % 360;
    }

    // Różnica dwóch kierunków: 0–180 stopni
    public static double RoznicaKatow(double a, double b)
    {
        double d = Math.Abs(a - b) % 360;
        return d > 180 ? 360 - d : d;
    }

    // Punkt przesunięty o 'metry' w kierunku 'kierunek' (do symulacji spaceru w demo)
    public static (double Lat, double Lng) Przesun(double lat, double lng, double kierunek, double metry)
    {
        double d = metry / PromienZiemiM;
        double k = DoRadianow(kierunek);
        double f1 = DoRadianow(lat), l1 = DoRadianow(lng);
        double f2 = Math.Asin(Math.Sin(f1) * Math.Cos(d) + Math.Cos(f1) * Math.Sin(d) * Math.Cos(k));
        double l2 = l1 + Math.Atan2(Math.Sin(k) * Math.Sin(d) * Math.Cos(f1), Math.Cos(d) - Math.Sin(f1) * Math.Sin(f2));
        return (f2 * 180 / Math.PI, l2 * 180 / Math.PI);
    }

    private static double DoRadianow(double stopnie) => stopnie * Math.PI / 180;
}
