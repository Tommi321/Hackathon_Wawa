namespace Tarcza.Wspolne.Modele;

// Wynik oceny zdarzenia. Liczy go SERWER (OcenaZgloszen.Ocen) po każdej zmianie i zapisuje
// razem ze składnikami, wersją konfiguracji i czasem (rozdz. 6 specyfikacji).
// Front tylko wyświetla. Offline może policzyć szacunek – wtedy Tymczasowa = true.
public class WynikOceny
{
    // ---------- Confidence Score: na ile zdarzenie jest wiarygodne ----------
    // 0–100. To punktacja, a nie prawdopodobieństwo.
    public int Pewnosc { get; set; }

    // Z czego wynika pewność (do pokazania na karcie)
    public List<string> SkladnikiPewnosci { get; set; } = new();

    // Ile różnych osób potwierdza (autor + obserwacje + głosy, każda osoba liczy się raz)
    public int NiezaleznychZrodel { get; set; }

    // ---------- Manipulation Risk: osobna ocena ----------
    public RyzykoManipulacji Ryzyko { get; set; }

    public List<string> PowodyRyzyka { get; set; } = new();

    // ---------- Priority Score: jak pilne / niebezpieczne ----------
    // Base Weight × Scale × Critical Infrastructure × Trend + Waiting Score
    public double Priorytet { get; set; }

    public PoziomPriorytetu Poziom { get; set; }

    public double Baza { get; set; }

    public double MnoznikSkali { get; set; } = 1;

    public bool SkalaNiepewna { get; set; }

    public double MnoznikWplywu { get; set; } = 1;

    public double MnoznikTrendu { get; set; } = 1;

    public double Oczekiwanie { get; set; }

    // P1 osiągnięte tylko dzięki czasowi oczekiwania – wymaga ponownej oceny
    public bool P1PrzezOczekiwanie { get; set; }

    public List<string> Uzasadnienie { get; set; } = new();

    // ---------- Jak pokazać mieszkańcowi ----------
    public RodzajOstrzezenia Ostrzezenie { get; set; }

    // Promień strefy na mapie (oszacowany obszar oddziaływania)
    public int PromienStrefyM { get; set; }

    public string? NajblizszyObiekt { get; set; }

    public double? OdlegloscObiektuM { get; set; }

    // ---------- Skąd ten wynik ----------
    public string WersjaKonfiguracji { get; set; } = "";

    public DateTime ObliczonoO { get; set; }

    public bool Tymczasowa { get; set; }
}
