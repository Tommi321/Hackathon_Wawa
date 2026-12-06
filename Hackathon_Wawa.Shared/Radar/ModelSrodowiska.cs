namespace Hackathon_Wawa.Shared.Radar;

// Otoczenie, które zmienia ruch zjawiska: wiatr i spadek terenu.
// Silnik zna tylko ten interfejs – źródło danych (Open-Meteo, DEM z plików, mock) można podmienić.
public interface IModelSrodowiska
{
    WiatrRadaru Wiatr(GeoPunkt p);

    SpadekTerenu Spadek(GeoPunkt p);
}

// Numeryczny model terenu: wysokość n.p.m. w punkcie
public interface IModelTerenu
{
    double WysokoscM(GeoPunkt p);
}

// Stały wiatr (pomiar z Open-Meteo albo wartość domyślna) + spadek liczony z modelu terenu.
// Działa bez internetu: wiatr podaje wywołujący (z pamięci telefonu albo z konfiguracji).
public sealed class ModelSrodowiska(WiatrRadaru wiatr, IModelTerenu teren) : IModelSrodowiska
{
    private const double Krok = 60;   // m – różnice skończone na siatce 120 m wygładzają drobne nierówności

    public WiatrRadaru Wiatr(GeoPunkt p) => wiatr;

    public SpadekTerenu Spadek(GeoPunkt p)
    {
        double zE = teren.WysokoscM(GeoRadar.Przesun(p, 90, Krok)), zW = teren.WysokoscM(GeoRadar.Przesun(p, 270, Krok));
        double zN = teren.WysokoscM(GeoRadar.Przesun(p, 0, Krok)), zS = teren.WysokoscM(GeoRadar.Przesun(p, 180, Krok));
        var podGore = new Xy((zE - zW) / (2 * Krok), (zN - zS) / (2 * Krok));   // gradient = kierunek wzrostu
        double nachylenie = podGore.Dlugosc;
        return nachylenie < 1e-5 ? new SpadekTerenu(0, 0) : new SpadekTerenu((podGore.Azymut + 180) % 360, nachylenie);
    }
}

// Uproszczony model terenu Warszawy (mock DEM do demo i pracy offline):
// dolina Wisły (~78 m n.p.m.), stroma skarpa warszawska po lewym brzegu (+~24 m na ~0,5–1 km),
// łagodnie wznoszący się płaski teren Pragi po prawym brzegu. Woda spływa w stronę rzeki.
// Produkcyjnie: implementacja IModelTerenu czytająca kafelki DEM (np. SRTM / NMT z geoportal.gov.pl).
public sealed class ModelTerenuWarszawy : IModelTerenu
{
    // Przybliżony nurt Wisły z południa na północ (mosty: Łazienkowski, Poniatowskiego, Świętokrzyski,
    // Śląsko-Dąbrowski, Gdański, Grota-Roweckiego, Skłodowskiej-Curie)
    private static readonly GeoPunkt[] Wisla =
    [
        new(52.150, 21.125), new(52.180, 21.100), new(52.210, 21.085), new(52.226, 21.058),
        new(52.234, 21.045), new(52.240, 21.035), new(52.247, 21.023), new(52.262, 21.001),
        new(52.288, 20.978), new(52.312, 20.958), new(52.345, 20.935)
    ];

    private const double PoziomRzeki = 78;
    private static readonly Uklad Uklad = new(new GeoPunkt(52.24, 21.02));
    private static readonly Xy[] Nurt = Wisla.Select(Uklad.DoXy).ToArray();

    public double WysokoscM(GeoPunkt p)
    {
        double d = OdlegloscOdRzeki(Uklad.DoXy(p));
        return d >= 0
            ? PoziomRzeki + 24 * (1 - Math.Exp(-d / 450)) + 0.002 * d                // lewy brzeg: skarpa, potem wysoczyzna
            : PoziomRzeki + 6 * (1 - Math.Exp(d / 1500)) + 0.0015 * -d;              // prawy brzeg: płasko
    }

    // Odległość od nurtu ze znakiem: dodatnia na zachód (lewy brzeg), ujemna na wschód
    private static double OdlegloscOdRzeki(Xy p)
    {
        double najblizej = double.MaxValue, znak = 1;
        for (int i = 0; i < Nurt.Length - 1; i++)
        {
            Xy a = Nurt[i], ab = Nurt[i + 1] - a, ap = p - a;
            double t = Math.Clamp((ap.X * ab.X + ap.Y * ab.Y) / (ab.X * ab.X + ab.Y * ab.Y), 0, 1);
            double odl = (ap - ab * t).Dlugosc;
            if (odl < najblizej)
            {
                najblizej = odl;
                znak = ab.X * ap.Y - ab.Y * ap.X >= 0 ? 1 : -1;   // po lewej stronie nurtu (patrząc z prądem) = zachód
            }
        }
        return znak * najblizej;
    }
}
