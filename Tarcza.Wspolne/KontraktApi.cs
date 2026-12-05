namespace Tarcza.Wspolne;

// Adresy endpointów w jednym miejscu. Frontend woła je przez HttpClient,
// a backend może użyć wzorów (…Wzor) w app.MapGet / [Route].
// Pełny opis z przykładami JSON: KONTRAKT_API.md w głównym folderze.
public static class KontraktApi
{
    public const string Kategorie = "api/kategorie";
    public const string Obiekty = "api/obiekty";
    public const string Zgloszenia = "api/zgloszenia";
    public const string Uzytkownicy = "api/uzytkownicy";            // tylko moderator (i lista do demo)
    public const string Konto = "api/konto";                        // własne konto
    public const string KontoTelefon = "api/konto/telefon";         // wyślij kod SMS
    public const string KontoTelefonPotwierdz = "api/konto/telefon/potwierdz";
    public const string KontoAlerty = "api/konto/alerty";           // alerty SMS + obszar
    public const string KontoTozsamosc = "api/konto/tozsamosc";     // potwierdzenie tożsamości (login.gov.pl)
    public const string Moderacja = "api/moderacja";                // nadużycia, audyt, log SMS
    public const string SmsPrzychodzace = "api/sms/przychodzace";   // webhook bramki SMS (zgłoszenia SMS-em)

    public const string ZgloszenieWzor = "api/zgloszenia/{id:int}";
    public const string OcenyWzor = "api/zgloszenia/{id:int}/oceny";
    public const string MediaWzor = "api/zgloszenia/{id:int}/media";
    public const string NaduzyciaWzor = "api/zgloszenia/{id:int}/naduzycia";
    public const string ModeracjaZgloszeniaWzor = "api/zgloszenia/{id:int}/moderacja";

    // Delta sync: tylko zdarzenia zmienione od podanego czasu (UTC, ISO 8601)
    public static string ZgloszeniaOd(DateTime? odUtc) =>
        odUtc is null ? Zgloszenia : $"{Zgloszenia}?zmienioneOd={Uri.EscapeDataString(odUtc.Value.ToString("O"))}";

    public static string Zgloszenie(int id) => $"api/zgloszenia/{id}";
    public static string Oceny(int id) => $"api/zgloszenia/{id}/oceny";
    public static string Media(int id) => $"api/zgloszenia/{id}/media";
    public static string Naduzycia(int id) => $"api/zgloszenia/{id}/naduzycia";
    public static string ModeracjaZgloszenia(int id) => $"api/zgloszenia/{id}/moderacja";
}
