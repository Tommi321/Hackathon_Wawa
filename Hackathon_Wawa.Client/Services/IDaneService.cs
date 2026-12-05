using Tarcza.Wspolne.Modele;

namespace Tarcza.Services;

// "Umowa" między stronami a danymi. Strony znają tylko ten interfejs –
// nie wiedzą, czy dane są testowe (FakeDaneService), czy z backendu (ApiDaneService).
// Tryb wybierasz w wwwroot/appsettings.json: "Dane:Tryb" = "Fake" albo "Api".
//
// Błędy:
//   InvalidOperationException   – akcja niedozwolona (np. ocena własnego zgłoszenia), komunikat do pokazania
//   UnauthorizedAccessException – brak uprawnień (np. moderacja przez mieszkańca)
//   HttpRequestException        – brak połączenia z serwerem (kolejka offline spróbuje później)
public interface IDaneService
{
    // Kiedy ostatnio udało się pobrać zdarzenia z serwera (null = nigdy). Pokazujemy to jako "Dane z 14:32".
    DateTime? DaneZ { get; }

    Task<List<Kategoria>> PobierzKategorieAsync();

    Task<List<ObiektKrytyczny>> PobierzObiektyAsync();

    Task<List<Zgloszenie>> PobierzZgloszeniaAsync();

    Task<Zgloszenie?> PobierzZgloszenieAsync(int id);

    Task<WynikWyslania> DodajZgloszenieAsync(NoweZgloszenie nowe);

    Task<Zgloszenie> OcenAsync(int zgloszenieId, NowaOcena ocena);

    Task<Media> DodajMediaAsync(int zgloszenieId, Guid idLokalne, PlikLokalny plik);

    Task ZglosNaduzycieAsync(int zgloszenieId, NoweNaduzycie naduzycie);

    Task<Zgloszenie> ModerujAsync(int zgloszenieId, DecyzjaModeratora decyzja);

    Task<List<Uzytkownik>> PobierzUzytkownikowAsync();

    Task<PanelModeracji> PobierzModeracjeAsync();

    // ---------- Własne konto, telefon i alerty SMS ----------

    Task<KontoUzytkownika> PobierzKontoAsync();

    // Zwraca kod tylko w trybie demo (bo SMS-a nie wysyłamy naprawdę); w trybie Api zwraca null
    Task<string?> WyslijKodSmsAsync(string telefon);

    Task<KontoUzytkownika> PotwierdzKodSmsAsync(string kod);

    Task<KontoUzytkownika> ZapiszAlertyAsync(UstawieniaAlertow ustawienia);

    // Potwierdzenie tożsamości (mObywatel / Profil Zaufany / bank przez login.gov.pl).
    // Wymagane do zgłaszania i oceniania. Tryb Api: wynik ma AdresPrzekierowania. Demo: od razu Konto.
    Task<WynikWeryfikacji> PotwierdzTozsamoscAsync(MetodaWeryfikacji metoda);

    // ---------- Symulacja bramki SMS (tylko tryb Fake) ----------

    bool BramkaSmsDemo { get; }

    // Udaje, że bramka SMS dostała zgłoszenie wysłane SMS-em z telefonu bez internetu
    Task<WynikWyslania> OdbierzSmsDemoAsync(string tresc);

    // Bramka wysłała SMS-y z ostrzeżeniem
    event Action<IReadOnlyList<SmsWychodzacy>>? SmsWyslane;
}
