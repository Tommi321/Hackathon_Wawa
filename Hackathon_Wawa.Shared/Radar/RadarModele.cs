namespace Hackathon_Wawa.Shared.Radar;

// Zjawiska, które się przemieszczają (zgłoszenia statyczne – wypadek, blokada – nie wchodzą do radaru)
public enum TypZjawiska
{
    Pozar,       // ogień i dym
    Chemiczne,   // chmura skażenia / gazu
    Zalanie      // fala powodziowa, woda spływająca ulicami
}

public static class TypZjawiskaRozszerzenia
{
    public static string Nazwa(this TypZjawiska t) => t switch
    {
        TypZjawiska.Pozar => "Pożar i dym",
        TypZjawiska.Chemiczne => "Chmura chemiczna",
        _ => "Fala powodziowa"
    };

    // Rodzaj zagrożenia kategorii (CategoryDto.HazardKind / RodzajZagrozenia w kliencie)
    public static TypZjawiska? ZRodzaju(string? rodzaj) => rodzaj switch
    {
        "Pozar" => TypZjawiska.Pozar,
        "Chemiczne" => TypZjawiska.Chemiczne,
        "Zalanie" => TypZjawiska.Zalanie,
        _ => null
    };
}

// Jedno zgłoszenie traktowane jak odczyt czujnika: co, gdzie, kiedy zaobserwowano
public sealed record Odczyt(string Id, TypZjawiska Typ, GeoPunkt Miejsce, DateTime CzasUtc, bool Symulowana = false);

// Wiatr meteorologiczny: KierunekZ – skąd wieje (270° = wiatr zachodni, niesie na wschód)
public sealed record WiatrRadaru(double KierunekZ, double PredkoscMs, bool Domyslny)
{
    public double KierunekDo => (KierunekZ + 180) % 360;
}

// Spadek terenu: w którą stronę teren opada i jak stromo (0,01 = 1% = 1 m na 100 m)
public sealed record SpadekTerenu(double AzymutWDol, double Nachylenie);

// Stożek predykcji: obszar, do którego zjawisko może dotrzeć w ciągu Minuty
public sealed record StozekPredykcji(int Minuty, IReadOnlyList<GeoPunkt> Obrys, GeoPunkt SrodekCzola, double PromienCzolaM, double PolKat);

// Kilka skorelowanych zgłoszeń = jedno przemieszczające się zjawisko
public sealed record Zjawisko(
    string Id,
    TypZjawiska Typ,
    IReadOnlyList<Odczyt> Odczyty,
    GeoPunkt Pozycja,                 // gdzie jest czoło zjawiska teraz (ekstrapolacja z ostatniej obserwacji)
    double Azymut,                    // kierunek ruchu po poprawkach środowiskowych
    double PredkoscMs,
    double AzymutObserwowany,         // sam ruch ze zgłoszeń
    double PredkoscObserwowanaMs,
    double PromienM,                  // promień obszaru objętego zjawiskiem teraz
    double Pewnosc,                   // 0–1
    WiatrRadaru Wiatr,
    SpadekTerenu Spadek,
    IReadOnlyList<StozekPredykcji> Stozki,   // od najkrótszego horyzontu do najdłuższego
    IReadOnlyList<string> Uzasadnienie,
    DateTime WyznaczonoUtc)
{
    public bool Symulowane => Odczyty.Any(o => o.Symulowana);

    public StozekPredykcji Najwiekszy => Stozki[^1];
}

// Wynik geofencingu dla jednego punktu (osoby) w stożku
public sealed record OcenaPunktu(
    Zjawisko Zjawisko,
    int MinutyDoDotarcia,             // 0 = zjawisko już tu jest
    int Stozek,                       // najmniejszy horyzont (15/30/60), w którym leży punkt
    double KierunekUcieczki,          // w poprzek kierunku ruchu, po stronie punktu
    double DystansDoWyjsciaM);        // ile iść w KierunekUcieczki, żeby opuścić największy stożek

// Jak zjawisko danego typu reaguje na otoczenie
public sealed record ParametryTypu(
    double MaksPredkoscMs,            // powyżej tej prędkości dwa zgłoszenia nie mogą być jednym zjawiskiem
    double PromienM,                  // promień obszaru wokół czoła
    double WplywWiatru,               // ułamek prędkości wiatru, z jakim wiatr niesie zjawisko
    double WplywSpadku);              // m/s na jednostkę nachylenia; > 0 – w dół stoku, < 0 – pod górę

// Wszystkie progi w jednym miejscu – do konfiguracji (appsettings) i kalibracji ze służbami
public sealed record UstawieniaRadaru
{
    public int[] HoryzontyMin { get; init; } = [15, 30, 60];

    // Bazowy półkąt stożka dla każdego horyzontu – im dalej w czasie, tym szerszy rozrzut
    public double[] PolKatyStopnie { get; init; } = [8, 12, 18];

    public double MaksPolKat { get; init; } = 45;

    public double OknoKorelacjiMin { get; init; } = 45;

    public double MaksOdlegloscKorelacjiM { get; init; } = 2500;

    // Bliżej niż tyle = to samo miejsce (potwierdzenie, a nie ruch)
    public double MinPrzesuniecieM { get; init; } = 60;

    // Nowe zgłoszenie dołączamy, gdy jego kierunek względem ostatniego nie odbiega bardziej od kursu
    public double MaksRoznicaKursu { get; init; } = 75;

    // Zjawisk, których ostatnie zgłoszenie jest starsze, nie prognozujemy
    public double MaksWiekMin { get; init; } = 180;

    // O ile maksymalnie przesuwamy czoło "do teraz" od ostatniego zgłoszenia
    public double MaksEkstrapolacjaMin { get; init; } = 30;

    // Zapas na zasięg stożka (prędkość z dwóch zgłoszeń jest niepewna)
    public double WspolczynnikBezpieczenstwa { get; init; } = 1.2;

    // Gdy nie ma pomiaru (brak internetu i pustej pamięci) – przeważające wiatry zachodnie w Warszawie
    public WiatrRadaru WiatrDomyslny { get; init; } = new(250, 4, Domyslny: true);

    public ParametryTypu Pozar { get; init; } = new(MaksPredkoscMs: 4, PromienM: 150, WplywWiatru: 0.5, WplywSpadku: -15);

    public ParametryTypu Chemiczne { get; init; } = new(MaksPredkoscMs: 8, PromienM: 200, WplywWiatru: 0.9, WplywSpadku: 10);

    public ParametryTypu Zalanie { get; init; } = new(MaksPredkoscMs: 3, PromienM: 120, WplywWiatru: 0, WplywSpadku: 60);

    public ParametryTypu Parametry(TypZjawiska t) => t switch
    {
        TypZjawiska.Pozar => Pozar,
        TypZjawiska.Chemiczne => Chemiczne,
        _ => Zalanie
    };
}
