using System.Text.Json.Serialization;

namespace Tarcza.Wspolne.Modele;

// Enumy idą w JSON-ie jako tekst. Statusy zdarzeń mają w API nazwy ze specyfikacji
// (UNVERIFIED, CORROBORATED, …) dzięki JsonStringEnumMemberName.
// W bazie (Entity Framework) enumy domyślnie zapisują się jako liczby – to nie przeszkadza.

[JsonConverter(typeof(JsonStringEnumConverter<Rola>))]
public enum Rola
{
    Mieszkaniec,
    Moderator,   // weryfikuje treści i pilnuje nadużyć – to NIE jest sztab kryzysowy
    Admin        // utrzymanie platformy
}

[JsonConverter(typeof(JsonStringEnumConverter<StatusKonta>))]
public enum StatusKonta
{
    Aktywne,
    Nieaktywne,   // brak aktywności > 30 dni
    Duch,         // brak aktywności > 90 dni (możliwe przejęcie konta)
    Zablokowane
}

// Statusy ze specyfikacji (rozdz. 5). Ryzyko manipulacji jest liczone osobno.
[JsonConverter(typeof(JsonStringEnumConverter<StatusZgloszenia>))]
public enum StatusZgloszenia
{
    [JsonStringEnumMemberName("UNVERIFIED")] Niezweryfikowane,  // jedno źródło albo za mało dowodów
    [JsonStringEnumMemberName("CORROBORATED")] Potwierdzone,    // kilka niezależnych źródeł (automatycznie)
    [JsonStringEnumMemberName("VERIFIED")] Zweryfikowane,       // sprawdził moderator
    [JsonStringEnumMemberName("DISPUTED")] Sporne,              // dużo zaprzeczeń – NIE usuwamy, tylko oznaczamy
    [JsonStringEnumMemberName("STALE")] Nieaktualne,            // brak nowych informacji (≠ rozwiązane!)
    [JsonStringEnumMemberName("RESOLVED")] Rozwiazane,          // zagrożenie minęło (moderator)
    [JsonStringEnumMemberName("FALSE_REPORT")] Falszywe         // fałszywe zgłoszenie (moderator)
}

// "Scale" ze specyfikacji: zasięg zdarzenia, a nie liczba głosów
[JsonConverter(typeof(JsonStringEnumConverter<Skala>))]
public enum Skala
{
    NieWiem,         // ×1 z oznaczeniem niepewności
    Punktowa,        // ×1    jedno miejsce
    Lokalna,         // ×1,3  budynek, kawałek ulicy
    WiekszyObszar,   // ×1,7  kilka ulic
    Rozlegla,        // ×2    osiedle
    BardzoDuza       // ×2,5  dzielnica i więcej
}

[JsonConverter(typeof(JsonStringEnumConverter<Odpowiedz>))]
public enum Odpowiedz
{
    NieWiem,
    Tak,
    Nie
}

// "Critical Infrastructure" ze specyfikacji. Sama bliskość obiektu daje najwyżej "Potencjalny".
[JsonConverter(typeof(JsonStringEnumConverter<Wplyw>))]
public enum Wplyw
{
    Brak,         // ×1
    Potencjalny,  // ×1,3
    Zagrozony,    // ×1,5  zagrożenie obiektu / osób narażonych
    Powazny       // ×2    poważne zagrożenie ciągłości działania
}

// "Trend" ze specyfikacji
[JsonConverter(typeof(JsonStringEnumConverter<Trend>))]
public enum Trend
{
    Poprawa,      // ×0,8 (potwierdzona poprawa)
    Stabilny,     // ×1   (też: nieznany)
    Pogorszenie,  // ×1,3
    Szybkie,      // ×1,5 szybkie pogorszenie
    Gwaltowne     // ×2   gwałtowne pogorszenie
}

[JsonConverter(typeof(JsonStringEnumConverter<TypObiektu>))]
public enum TypObiektu
{
    Szpital,
    Dps,        // dom pomocy społecznej
    Szkola,
    Schron,
    PunktWody,
    Wodociagi,
    Apteka,
    PunktZbiorki
}

[JsonConverter(typeof(JsonStringEnumConverter<ZrodloZgloszenia>))]
public enum ZrodloZgloszenia
{
    Aplikacja,
    Sms        // zgłoszenie przyszło SMS-em (telefon bez internetu)
}

[JsonConverter(typeof(JsonStringEnumConverter<TypMediow>))]
public enum TypMediow
{
    Zdjecie,
    Film
}

[JsonConverter(typeof(JsonStringEnumConverter<StatusMediow>))]
public enum StatusMediow
{
    Oczekuje,       // czeka na moderację
    Zaakceptowane,
    Ukryte          // ukryte przez moderatora (np. dane wrażliwe poszkodowanych)
}

[JsonConverter(typeof(JsonStringEnumConverter<PowodNaduzycia>))]
public enum PowodNaduzycia
{
    Falszywe,
    Spam,
    DaneWrazliwe,         // np. twarz poszkodowanego, adres, numer telefonu
    NieodpowiednieMedia,
    Inne
}

// ---------- Wyniki liczone przez OcenaZgloszen ----------

[JsonConverter(typeof(JsonStringEnumConverter<PoziomPriorytetu>))]
public enum PoziomPriorytetu
{
    Krytyczne = 1,   // P1 czerwony       ≥ 15
    Pilne = 2,       // P2 pomarańczowy   8 – <15
    Wazne = 3,       // P3 żółty          4 – <8
    Drobne = 4       // P4 zielony        < 4 (drobne zdarzenie, nie gwarancja bezpieczeństwa)
}

// Jak pokazać zdarzenie mieszkańcowi. Priorytet NIE jest mnożony przez pewność –
// zamiast tego łączymy obie oceny w komunikat (rozdz. 5 specyfikacji).
[JsonConverter(typeof(JsonStringEnumConverter<RodzajOstrzezenia>))]
public enum RodzajOstrzezenia
{
    MocneOstrzezenie,     // wysoki priorytet + wysoka pewność
    DoWeryfikacji,        // wysoki priorytet + niska pewność: potencjalne zagrożenie
    Informacja,           // niski priorytet + wysoka pewność
    NiepewnaInformacja,   // niski priorytet + niska pewność
    PunktPomocy,          // punkt pomocy / ewakuacji (nie zagrożenie)
    Zamkniete             // rozwiązane albo fałszywe
}

[JsonConverter(typeof(JsonStringEnumConverter<RyzykoManipulacji>))]
public enum RyzykoManipulacji
{
    Niskie,
    Srednie,
    Wysokie
}

// Jak potwierdzono tożsamość. W prawdziwej wersji: login.gov.pl (Węzeł Krajowy) –
// mObywatel, Profil Zaufany albo logowanie przez bank. Tarcza nie widzi hasła ani danych z dowodu.
[JsonConverter(typeof(JsonStringEnumConverter<MetodaWeryfikacji>))]
public enum MetodaWeryfikacji
{
    Brak,
    MObywatel,
    Bank,
    ProfilZaufany
}
