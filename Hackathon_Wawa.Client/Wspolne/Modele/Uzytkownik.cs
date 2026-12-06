namespace Tarcza.Wspolne.Modele;

// Tabela "Uzytkownik". Rola zastępuje osobną tabelę "Admin".
public class Uzytkownik
{
    public int Id { get; set; }

    public string Nick { get; set; } = "";
    public string? AdresEmail { get; set; }
    public bool EmailPotwierdzony { get; set; }

    public Rola Rola { get; set; } = Rola.Mieszkaniec;

    // Trust Score 0–100: reputacja oparta na ZWERYFIKOWANEJ historii (decyzje moderatora),
    // a nie na wzajemnym głosowaniu. Nowe konto startuje od 50.
    public int PunktyWiarygodnosci { get; set; } = 50;

    public StatusKonta Status { get; set; } = StatusKonta.Aktywne;

    // Potwierdzony numer telefonu (kod SMS). Jeden numer = jedno konto (ochrona przed farmą kont).
    public bool Zweryfikowany { get; set; }

    // Tożsamość potwierdzona przez login.gov.pl (mObywatel / Profil Zaufany / bank).
    // WYMAGANA do zgłaszania i oceniania. Backend NIE zapisuje imienia, nazwiska ani PESEL –
    // tylko ten znacznik, metodę, datę i skrót HMAC z PESEL (zasada: 1 osoba = 1 konto).
    public bool TozsamoscPotwierdzona { get; set; }

    public MetodaWeryfikacji MetodaWeryfikacji { get; set; }

    public DateTime? DataWeryfikacji { get; set; }

    // Wszystkie daty w UTC
    public DateTime DataRejestracji { get; set; } = DateTime.UtcNow;

    public DateTime OstatniaAktywnosc { get; set; } = DateTime.UtcNow;
}

// GET api/konto – dane WŁASNEGO konta (nigdy cudzego). Numer telefonu wraca zamaskowany.
public class KontoUzytkownika
{
    public int UzytkownikId { get; set; }

    public string? Telefon { get; set; }          // np. "+48 *** *** 412"

    public bool TelefonZweryfikowany { get; set; }

    public bool TozsamoscPotwierdzona { get; set; }

    public MetodaWeryfikacji MetodaWeryfikacji { get; set; }

    public DateTime? DataWeryfikacji { get; set; }

    // Alerty SMS: dochodzą bez internetu (sieć komórkowa). Tylko potwierdzone P1–P2 w obszarze.
    public bool AlertySms { get; set; }

    // Obszar alertów wybrany przez użytkownika (zamiast śledzenia, gdzie ktoś jest)
    public double? ObszarLat { get; set; }

    public double? ObszarLng { get; set; }

    public double ObszarPromienKm { get; set; } = 2;
}

// POST api/konto/tozsamosc – początek potwierdzenia tożsamości
public class ProsbaOWeryfikacje
{
    public MetodaWeryfikacji Metoda { get; set; }
}

// Odpowiedź: w prawdziwej wersji adres login.gov.pl, na który przekierowujemy użytkownika
// (po powrocie backend sam zapisuje wynik). W trybie demo od razu gotowe konto.
public class WynikWeryfikacji
{
    public string? AdresPrzekierowania { get; set; }

    public KontoUzytkownika? Konto { get; set; }
}

// POST api/konto/telefon
public class ProsbaOKod
{
    public string Telefon { get; set; } = "";
}

// POST api/konto/telefon/potwierdz
public class PotwierdzenieKodu
{
    public string Kod { get; set; } = "";
}

// PUT api/konto/alerty
public class UstawieniaAlertow
{
    public bool AlertySms { get; set; }

    public double? ObszarLat { get; set; }

    public double? ObszarLng { get; set; }

    public double ObszarPromienKm { get; set; } = 2;
}
