using System.ComponentModel.DataAnnotations;

namespace Tarcza.Wspolne.Modele;

// Tabela "Zgloszenie" = Incident ze specyfikacji: ZAGREGOWANE zdarzenie.
// Pierwsza obserwacja (autor) jest w polach poniżej, kolejne zgłoszenia tego samego
// zdarzenia trafiają do Obserwacje (oryginały zostają). Głosy "nadal jest / nie ma" są w Oceny.
public class Zgloszenie
{
    public int Id { get; set; }

    // Nadawane w telefonie (Guid.NewGuid()). Gdy zgłoszenie zrobione offline dotrze dwa razy
    // (np. SMS-em i potem z aplikacji), backend po tym polu pozna, że to to samo.
    public Guid IdLokalne { get; set; }

    public ZrodloZgloszenia Zrodlo { get; set; } = ZrodloZgloszenia.Aplikacja;

    public int AutorId { get; set; }

    // Nick widzi tylko autor i moderator. Inni dostają "Mieszkaniec" (ochrona historii ruchu).
    public string AutorNick { get; set; } = "";

    // Waga autora w chwili zgłoszenia. Ustawia backend: OcenaZgloszen.WagaGlosu(autor, teraz).
    public double WagaAutora { get; set; }

    // Konto młodsze niż 7 dni – liczone razem z innymi nowymi kontami (limit wpływu, anty-Sybil)
    public bool AutorNoweKonto { get; set; }

    public int KategoriaId { get; set; }

    public string Opis { get; set; } = "";

    // Opcjonalny opis miejsca ("róg Puławskiej i Madalińskiego")
    public string? Adres { get; set; }

    public double Lat { get; set; }

    public double Lng { get; set; }

    // Dokładność GPS w metrach (null = nieznana, np. miejsce zaznaczone ręcznie)
    public int? DokladnoscM { get; set; }

    // true = serwer przybliżył lokalizację do kratki ~200 m (kategoria wrażliwa)
    public bool LokalizacjaPrzyblizona { get; set; }

    public Skala Skala { get; set; }

    public Odpowiedz ZagrozenieZycia { get; set; }

    // Ocena moderatora (Assessment). null = liczone automatycznie.
    public Wplyw? OcenaWplywu { get; set; }

    public Trend? OcenaTrendu { get; set; }

    // Czas obserwacji z telefonu (UTC). Może być wcześniejszy niż DataOdebrania (offline)
    // i NIE wpływa na punkty – czas oczekiwania liczymy z zegara serwera.
    public DateTime DataObserwacji { get; set; }

    // Kiedy serwer dostał zgłoszenie (UTC, zegar serwera)
    public DateTime DataOdebrania { get; set; }

    // Ostatnia zmiana: nowy głos, obserwacja, zdjęcie albo decyzja (UTC, zegar serwera)
    public DateTime DataAktualizacji { get; set; }

    // Po tym czasie bez nowych informacji zdarzenie jest "Nieaktualne" (UTC)
    public DateTime WygasaO { get; set; }

    // Status liczony przez OcenaZgloszen.AktualizujStatus (nie ustawiaj ręcznie)
    public StatusZgloszenia Status { get; set; } = StatusZgloszenia.Niezweryfikowane;

    // Decyzja moderatora: Zweryfikowane, Rozwiazane albo Falszywe (null = brak)
    public StatusZgloszenia? Decyzja { get; set; }

    // Kto podjął PIERWSZĄ decyzję. Punkty przyznajemy tylko raz.
    public int? ZweryfikowalId { get; set; }

    // Ile razy ktoś zgłosił nadużycie (widzi moderator)
    public int LiczbaNaduzyc { get; set; }

    public List<Ocena> Oceny { get; set; } = new();

    public List<Obserwacja> Obserwacje { get; set; } = new();

    public List<Media> Media { get; set; } = new();

    // Ocena policzona przez SERWER (pewność, priorytet, ryzyko, uzasadnienie).
    // Klient tylko ją wyświetla. Gdy jej brak (offline), front liczy szacunek "tymczasowy".
    public WynikOceny? Wynik { get; set; }
}

// Tabela "Ocena" – głos w stylu Yanosika. Jeden AKTYWNY głos na konto i zdarzenie:
// ponowny głos tej samej osoby zastępuje poprzedni.
public class Ocena
{
    public int Id { get; set; }

    public int ZgloszenieId { get; set; }

    // Idempotencja: ten sam głos wysłany drugi raz (offline) nie liczy się podwójnie
    public Guid IdLokalne { get; set; }

    public int UzytkownikId { get; set; }

    public string UzytkownikNick { get; set; } = "";

    // true = "Nadal jest", false = "Nie ma / kwestionuję"
    public bool CzyPotwierdza { get; set; }

    // Opcjonalnie: czy jest gorzej/lepiej (Pogorszenie / Stabilny / Poprawa) – z tego liczymy trend
    public Trend? Zmiana { get; set; }

    // Waga głosu w chwili oddania. Ustawia backend: OcenaZgloszen.WagaGlosu(uzytkownik, teraz).
    public double WagaGlosu { get; set; }

    public bool ZNowegoKonta { get; set; }

    // Zegar serwera
    public DateTime Data { get; set; }
}

// Tabela "Obserwacja" = Report ze specyfikacji: pojedyncze zgłoszenie dołączone do zdarzenia.
// Liczba obserwacji ≠ liczba niezależnych świadków (ta sama osoba liczy się raz).
public class Obserwacja
{
    public int Id { get; set; }

    public int ZgloszenieId { get; set; }

    public Guid IdLokalne { get; set; }

    public ZrodloZgloszenia Zrodlo { get; set; }

    public int AutorId { get; set; }

    public string AutorNick { get; set; } = "";

    public double WagaAutora { get; set; }

    public bool ZNowegoKonta { get; set; }

    public string Opis { get; set; } = "";

    public double Lat { get; set; }

    public double Lng { get; set; }

    public int? DokladnoscM { get; set; }

    public Skala Skala { get; set; }

    public DateTime DataObserwacji { get; set; }

    public DateTime DataOdebrania { get; set; }
}

// Tabela "Media" – zdjęcia i krótkie filmy. Nie są dowodem rozstrzygającym.
public class Media
{
    public int Id { get; set; }

    public int ZgloszenieId { get; set; }

    public Guid IdLokalne { get; set; }

    public int AutorId { get; set; }

    public TypMediow Typ { get; set; }

    public string Url { get; set; } = "";

    public string? MiniaturaUrl { get; set; }

    public long RozmiarB { get; set; }

    public double? CzasTrwaniaS { get; set; }

    public DateTime DataDodania { get; set; }

    public StatusMediow Status { get; set; } = StatusMediow.Oczekuje;
}

// ---------- To wysyła frontend (DTO) ----------

// POST api/zgloszenia
public class NoweZgloszenie
{
    public Guid IdLokalne { get; set; } = Guid.NewGuid();

    public int AutorId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Wybierz, co się dzieje")]
    public int KategoriaId { get; set; }

    [StringLength(500, ErrorMessage = "Maksymalnie 500 znaków")]
    public string Opis { get; set; } = "";

    [StringLength(120, ErrorMessage = "Maksymalnie 120 znaków")]
    public string? Adres { get; set; }

    public double Lat { get; set; }

    public double Lng { get; set; }

    public int? DokladnoscM { get; set; }

    public Skala Skala { get; set; }

    public Odpowiedz ZagrozenieZycia { get; set; }

    // Czas z telefonu – tylko informacyjnie
    public DateTime DataObserwacji { get; set; } = DateTime.UtcNow;

    public ZrodloZgloszenia Zrodlo { get; set; } = ZrodloZgloszenia.Aplikacja;
}

// Odpowiedź na POST api/zgloszenia
public class WynikWyslania
{
    public Zgloszenie Zgloszenie { get; set; } = new();

    // true = serwer dołączył zgłoszenie do istniejącego zdarzenia (to samo miejsce, kategoria, czas)
    public bool Dolaczono { get; set; }

    // true = to samo IdLokalne już było (ponowna wysyłka po utracie potwierdzenia)
    public bool Powtorzone { get; set; }
}

// POST api/zgloszenia/{id}/oceny
public class NowaOcena
{
    public Guid IdLokalne { get; set; } = Guid.NewGuid();

    public int UzytkownikId { get; set; }

    public bool CzyPotwierdza { get; set; }

    public Trend? Zmiana { get; set; }

    public DateTime DataObserwacji { get; set; } = DateTime.UtcNow;
}

// POST api/zgloszenia/{id}/naduzycia
public class NoweNaduzycie
{
    public Guid IdLokalne { get; set; } = Guid.NewGuid();

    public int UzytkownikId { get; set; }

    public PowodNaduzycia Powod { get; set; }

    [StringLength(300)]
    public string? Opis { get; set; }

    public int? MediaId { get; set; }
}

// PUT api/zgloszenia/{id}/moderacja – tylko Moderator/Admin (sprawdza backend!)
public class DecyzjaModeratora
{
    public int UzytkownikId { get; set; }

    // Zweryfikowane / Rozwiazane / Falszywe, albo Niezweryfikowane = cofnij decyzję
    public StatusZgloszenia? Status { get; set; }

    // Ocena składników priorytetu (null = bez zmian)
    public Skala? Skala { get; set; }

    public Wplyw? Wplyw { get; set; }

    public Trend? Trend { get; set; }

    // Moderacja zdjęcia/filmu
    public int? MediaId { get; set; }

    public StatusMediow? StatusMediow { get; set; }

    public string? Notatka { get; set; }
}

// ---------- Moderacja (GET api/moderacja) ----------

public class ZgloszenieNaduzycia
{
    public int Id { get; set; }

    public int ZgloszenieId { get; set; }

    public int UzytkownikId { get; set; }

    public string UzytkownikNick { get; set; } = "";

    public PowodNaduzycia Powod { get; set; }

    public string? Opis { get; set; }

    public int? MediaId { get; set; }

    public DateTime Data { get; set; }
}

// Audyt: każda zmiana ocen, moderacji, ról i konfiguracji
public class WpisAudytu
{
    public int Id { get; set; }

    public DateTime Data { get; set; }

    public int UzytkownikId { get; set; }

    public string UzytkownikNick { get; set; } = "";

    public string Akcja { get; set; } = "";

    public int? ZgloszenieId { get; set; }

    public string? Szczegoly { get; set; }
}

// SMS wysłany przez bramkę (ostrzeżenie do osób w obszarze)
public class SmsWychodzacy
{
    public int Id { get; set; }

    public DateTime Data { get; set; }

    public int DoUzytkownikId { get; set; }

    // Zamaskowany numer, np. "+48 *** *** 412"
    public string Odbiorca { get; set; } = "";

    public string Tresc { get; set; } = "";

    public int ZgloszenieId { get; set; }
}

public class PanelModeracji
{
    public List<ZgloszenieNaduzycia> Naduzycia { get; set; } = new();

    public List<WpisAudytu> Audyt { get; set; } = new();

    public List<SmsWychodzacy> Sms { get; set; } = new();
}
