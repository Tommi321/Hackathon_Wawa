namespace Tarcza.Wspolne.Modele;

// Tabela "Kategoria". Tabela zamiast enuma, żeby wagi i czasy dało się zmienić
// pod konkretny kryzys (blackout, powódź) bez zmiany kodu. Wagi = "Base Weight" ze specyfikacji.
public class Kategoria
{
    public int Id { get; set; }

    public string Nazwa { get; set; } = "";

    // Klasa ikony z Bootstrap Icons, np. "bi-fire" (https://icons.getbootstrap.com)
    public string Ikona { get; set; } = "bi-exclamation-circle";

    // Base Weight: zagrożenie życia 15, zawalenie 12, pożar/chemia 10, powódź/pilna pomoc 8,
    // woda 5, prąd/łączność 4, droga 3, drzewo 2, drobne 1
    public double WagaBazowa { get; set; } = 3;

    // TTL: po tylu minutach bez nowych informacji zdarzenie jest "Nieaktualne" (STALE).
    // Każde potwierdzenie przedłuża ten czas.
    public int CzasWaznosciMin { get; set; } = 120;

    // Promień strefy na mapie, gdy zgłaszający nie wie, jak duży jest obszar
    public int PromienStrefyM { get; set; } = 150;

    // Wrażliwa kategoria (np. osoba potrzebująca pomocy): inni widzą tylko obszar ok. 200 m,
    // bez opisu i adresu. Dokładne miejsce zna autor i moderator.
    public bool Wrazliwa { get; set; }

    // Punkt pomocy / ewakuacji – informacja, a nie zagrożenie (niebieski punkt, bez alertów)
    public bool PunktPomocy { get; set; }

    // Jak zagrożenie rozchodzi się w terenie – kształt strefy rażenia w "Bezpiecznym korytarzu".
    // Nieokreslone = rozpoznajemy po nazwie (StrefyRazenia.RodzajDla).
    public RodzajZagrozenia Zagrozenie { get; set; }

    // Gdzie jeszcze to zgłosić (Tarcza nie powiadamia służb). Formularz pokazuje kartę z przyciskiem "Zadzwoń".
    // np. 991 – pogotowie energetyczne: numer łączy z operatorem sieci z danego terenu (Tauron, PGE, Enea, Energa, Stoen…).
    // Puste = brak karty. Bez numeru, a z samą wskazówką = karta "Dobrze wiedzieć".
    public string? NumerSluzby { get; set; }

    public string? NazwaSluzby { get; set; }

    public string? WskazowkaSluzby { get; set; }
}

// Tabela "ObiektKrytyczny" – szpitale, DPS-y, szkoły, schrony, wodociągi...
// Zgłoszenie blisko takiego obiektu to "potencjalny wpływ" (×1,3).
public class ObiektKrytyczny
{
    public int Id { get; set; }

    public string Nazwa { get; set; } = "";

    public TypObiektu Typ { get; set; }

    public double Lat { get; set; }

    public double Lng { get; set; }

    // false = chroniona infrastruktura (np. wodociągi): liczy się do priorytetu,
    // ale nie pokazujemy jej na publicznej mapie (rozdz. 7 specyfikacji)
    public bool Publiczny { get; set; } = true;
}
