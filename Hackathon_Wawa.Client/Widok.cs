using System.Globalization;
using Tarcza.Services;
using Tarcza.Wspolne.Modele;

namespace Tarcza;

// Ładne polskie nazwy, ikony i klasy CSS do wyświetlania.
// Użycie w .razor:  @z.Status.Nazwa()   albo   class="@wynik.Poziom.Klasa()"
public static class Widok
{
    // ---------- Priorytet ----------
    public static string Nazwa(this PoziomPriorytetu p) => p switch
    {
        PoziomPriorytetu.Krytyczne => "P1 Krytyczne",
        PoziomPriorytetu.Pilne => "P2 Pilne",
        PoziomPriorytetu.Wazne => "P3 Ważne",
        _ => "P4 Drobne"
    };

    public static string Krotko(this PoziomPriorytetu p) => $"P{(int)p}";

    // .p1 … .p4 w app.css ustawiają kolor (czerwony, pomarańczowy, żółty, zielony)
    public static string Klasa(this PoziomPriorytetu p) => $"p{(int)p}";

    // ---------- Status zdarzenia (nazwy ze specyfikacji w nawiasie w API) ----------
    public static string Nazwa(this StatusZgloszenia s) => s switch
    {
        StatusZgloszenia.Niezweryfikowane => "Niezweryfikowane",
        StatusZgloszenia.Potwierdzone => "Potwierdzone przez mieszkańców",
        StatusZgloszenia.Zweryfikowane => "Zweryfikowane",
        StatusZgloszenia.Sporne => "Sporne",
        StatusZgloszenia.Nieaktualne => "Nieaktualne",
        StatusZgloszenia.Rozwiazane => "Rozwiązane",
        _ => "Fałszywe"
    };

    public static string Krotko(this StatusZgloszenia s) => s switch
    {
        StatusZgloszenia.Potwierdzone => "Potwierdzone",
        _ => s.Nazwa()
    };

    // Symbol obok koloru – pewności nie sugerujemy samym kolorem
    public static string Ikona(this StatusZgloszenia s) => s switch
    {
        StatusZgloszenia.Niezweryfikowane => "bi-question-circle",
        StatusZgloszenia.Potwierdzone => "bi-people",
        StatusZgloszenia.Zweryfikowane => "bi-patch-check-fill",
        StatusZgloszenia.Sporne => "bi-exclamation-diamond",
        StatusZgloszenia.Nieaktualne => "bi-clock-history",
        StatusZgloszenia.Rozwiazane => "bi-check2-all",
        _ => "bi-x-octagon"
    };

    public static string Klasa(this StatusZgloszenia s) => s switch
    {
        StatusZgloszenia.Niezweryfikowane => "st-niezweryfikowane",
        StatusZgloszenia.Potwierdzone => "st-potwierdzone",
        StatusZgloszenia.Zweryfikowane => "st-zweryfikowane",
        StatusZgloszenia.Sporne => "st-sporne",
        StatusZgloszenia.Nieaktualne => "st-nieaktualne",
        StatusZgloszenia.Rozwiazane => "st-rozwiazane",
        _ => "st-falszywe"
    };

    public static string Kod(this StatusZgloszenia s) => s switch
    {
        StatusZgloszenia.Niezweryfikowane => "UNVERIFIED",
        StatusZgloszenia.Potwierdzone => "CORROBORATED",
        StatusZgloszenia.Zweryfikowane => "VERIFIED",
        StatusZgloszenia.Sporne => "DISPUTED",
        StatusZgloszenia.Nieaktualne => "STALE",
        StatusZgloszenia.Rozwiazane => "RESOLVED",
        _ => "FALSE_REPORT"
    };

    public static string Opis(this StatusZgloszenia s) => s switch
    {
        StatusZgloszenia.Niezweryfikowane => "Za mało niezależnych źródeł, żeby uznać to za pewne.",
        StatusZgloszenia.Potwierdzone => "Potwierdziło kilka niezależnych osób. Moderator jeszcze nie sprawdzał.",
        StatusZgloszenia.Zweryfikowane => "Sprawdzone przez moderatora platformy.",
        StatusZgloszenia.Sporne => "Część osób zaprzecza. Nie usuwamy zdarzenia – może być prawdziwe.",
        StatusZgloszenia.Nieaktualne => "Brak nowych informacji. To nie znaczy, że zagrożenie minęło.",
        StatusZgloszenia.Rozwiazane => "Zagrożenie minęło.",
        _ => "Zgłoszenie okazało się fałszywe."
    };

    // ---------- Komunikat dla mieszkańca ----------
    public static string Nazwa(this RodzajOstrzezenia r) => r switch
    {
        RodzajOstrzezenia.MocneOstrzezenie => "Mocne ostrzeżenie",
        RodzajOstrzezenia.DoWeryfikacji => "Możliwe zagrożenie – niepotwierdzone",
        RodzajOstrzezenia.Informacja => "Potwierdzona informacja",
        RodzajOstrzezenia.NiepewnaInformacja => "Niepotwierdzona informacja",
        RodzajOstrzezenia.PunktPomocy => "Punkt pomocy",
        _ => "Zamknięte"
    };

    public static string Ikona(this RodzajOstrzezenia r) => r switch
    {
        RodzajOstrzezenia.MocneOstrzezenie => "bi-exclamation-octagon-fill",
        RodzajOstrzezenia.DoWeryfikacji => "bi-patch-question-fill",
        RodzajOstrzezenia.Informacja => "bi-info-circle-fill",
        RodzajOstrzezenia.NiepewnaInformacja => "bi-question-circle",
        RodzajOstrzezenia.PunktPomocy => "bi-life-preserver",
        _ => "bi-check2-all"
    };

    public static string Klasa(this RodzajOstrzezenia r) => r switch
    {
        RodzajOstrzezenia.MocneOstrzezenie => "oz-mocne",
        RodzajOstrzezenia.DoWeryfikacji => "oz-weryfikacja",
        RodzajOstrzezenia.Informacja => "oz-info",
        RodzajOstrzezenia.NiepewnaInformacja => "oz-niepewne",
        RodzajOstrzezenia.PunktPomocy => "oz-pomoc",
        _ => "oz-zamkniete"
    };

    // ---------- Ryzyko manipulacji ----------
    public static string Nazwa(this RyzykoManipulacji r) => r switch
    {
        RyzykoManipulacji.Wysokie => "Wysokie",
        RyzykoManipulacji.Srednie => "Średnie",
        _ => "Niskie"
    };

    public static string Klasa(this RyzykoManipulacji r) => r switch
    {
        RyzykoManipulacji.Wysokie => "ryzyko-wysokie",
        RyzykoManipulacji.Srednie => "ryzyko-srednie",
        _ => "ryzyko-niskie"
    };

    // ---------- Formularz ----------
    public static string Nazwa(this Skala s) => s switch
    {
        Skala.Punktowa => "Jedno miejsce",
        Skala.Lokalna => "Budynek / kawałek ulicy",
        Skala.WiekszyObszar => "Kilka ulic",
        Skala.Rozlegla => "Osiedle",
        Skala.BardzoDuza => "Dzielnica i więcej",
        _ => "Nie wiem"
    };

    public static string Nazwa(this Odpowiedz o) => o switch
    {
        Odpowiedz.Tak => "Tak",
        Odpowiedz.Nie => "Nie",
        _ => "Nie wiem"
    };

    public static string Nazwa(this Wplyw w) => w switch
    {
        Wplyw.Potencjalny => "Potencjalny (×1,3)",
        Wplyw.Zagrozony => "Zagrożenie obiektu (×1,5)",
        Wplyw.Powazny => "Poważne zagrożenie (×2)",
        _ => "Brak (×1)"
    };

    public static string Nazwa(this Trend t) => t switch
    {
        Trend.Poprawa => "Poprawa (×0,8)",
        Trend.Pogorszenie => "Pogorszenie (×1,3)",
        Trend.Szybkie => "Szybkie pogorszenie (×1,5)",
        Trend.Gwaltowne => "Gwałtowne (×2)",
        _ => "Stabilny (×1)"
    };

    public static string Nazwa(this ZrodloZgloszenia z) => z == ZrodloZgloszenia.Sms ? "SMS (bez internetu)" : "Aplikacja";

    public static string Nazwa(this PowodNaduzycia p) => p switch
    {
        PowodNaduzycia.Falszywe => "Fałszywe zgłoszenie",
        PowodNaduzycia.Spam => "Spam / reklama",
        PowodNaduzycia.DaneWrazliwe => "Dane wrażliwe (twarz, adres, telefon)",
        PowodNaduzycia.NieodpowiednieMedia => "Nieodpowiednie zdjęcie lub film",
        _ => "Inny powód"
    };

    public static string Nazwa(this StatusMediow s) => s switch
    {
        StatusMediow.Zaakceptowane => "Widoczne",
        StatusMediow.Ukryte => "Ukryte przez moderatora",
        _ => "Czeka na moderację"
    };

    // ---------- Kolejka offline ----------
    public static string Nazwa(this StatusOperacji s) => s switch
    {
        StatusOperacji.Lokalna => "Zapisane w telefonie",
        StatusOperacji.Oczekuje => "Czeka na sieć",
        StatusOperacji.Wyslana => "Wysłane – czeka na potwierdzenie",
        StatusOperacji.Przyjeta => "Przyjęte przez serwer",
        _ => "Odrzucone"
    };

    public static string Ikona(this StatusOperacji s) => s switch
    {
        StatusOperacji.Lokalna => "bi-phone",
        StatusOperacji.Oczekuje => "bi-cloud-slash",
        StatusOperacji.Wyslana => "bi-cloud-arrow-up",
        StatusOperacji.Przyjeta => "bi-cloud-check",
        _ => "bi-x-circle"
    };

    public static string Klasa(this StatusOperacji s) => s switch
    {
        StatusOperacji.Przyjeta => "op-ok",
        StatusOperacji.Odrzucona => "op-blad",
        StatusOperacji.Wyslana => "op-wysylka",
        _ => "op-czeka"
    };

    // ---------- Obiekty krytyczne ----------
    public static string Nazwa(this TypObiektu t) => t switch
    {
        TypObiektu.Szpital => "Szpital",
        TypObiektu.Dps => "Dom pomocy społecznej",
        TypObiektu.Szkola => "Szkoła",
        TypObiektu.Schron => "Schronienie",
        TypObiektu.PunktWody => "Punkt wody",
        TypObiektu.Apteka => "Apteka",
        TypObiektu.PunktZbiorki => "Punkt zbiórki",
        _ => "Wodociągi"
    };

    public static string Ikona(this TypObiektu t) => t switch
    {
        TypObiektu.Szpital => "bi-hospital",
        TypObiektu.Dps => "bi-house-heart",
        TypObiektu.Szkola => "bi-mortarboard",
        TypObiektu.Schron => "bi-shield-shaded",
        TypObiektu.PunktWody => "bi-cup-straw",
        TypObiektu.Apteka => "bi-capsule",
        TypObiektu.PunktZbiorki => "bi-people-fill",
        _ => "bi-moisture"
    };

    // ---------- Bezpieczny korytarz (kolory te same co w wwwroot/js/korytarz.js) ----------
    public static string Nazwa(this TypPunktu t) => t switch
    {
        TypPunktu.PunktZbiorki => "Punkt zbiórki",
        TypPunktu.Szpital => "Szpital",
        TypPunktu.Schron => "Schron",
        TypPunktu.Studnia => "Studnia oligoceńska",
        _ => "Apteka"
    };

    public static string NazwaMnoga(this TypPunktu t) => t switch
    {
        TypPunktu.PunktZbiorki => "Punkty zbiórki",
        TypPunktu.Szpital => "Szpitale",
        TypPunktu.Schron => "Schrony",
        TypPunktu.Studnia => "Studnie",
        _ => "Apteki"
    };

    public static string Ikona(this TypPunktu t) => t switch
    {
        TypPunktu.PunktZbiorki => "bi-people-fill",
        TypPunktu.Szpital => "bi-hospital",
        TypPunktu.Schron => "bi-shield-shaded",
        TypPunktu.Studnia => "bi-droplet-fill",
        _ => "bi-capsule"
    };

    public static string Kolor(this TypPunktu t) => t switch
    {
        TypPunktu.PunktZbiorki => "#2F9E44",
        TypPunktu.Szpital => "#C2255C",
        TypPunktu.Schron => "#5F3DC4",
        TypPunktu.Studnia => "#1098AD",
        _ => "#364FC7"
    };

    public static string Nazwa(this RodzajZagrozenia r) => r switch
    {
        RodzajZagrozenia.Chemiczne => "Chemiczne – smuga z wiatrem",
        RodzajZagrozenia.Pozar => "Pożar – dym z wiatrem",
        RodzajZagrozenia.Zalanie => "Zalanie",
        RodzajZagrozenia.Statyczne => "Przeszkoda",
        _ => "Inne"
    };

    public static string Kolor(this RodzajZagrozenia r) => r switch
    {
        RodzajZagrozenia.Chemiczne => "#E8590C",
        RodzajZagrozenia.Pozar => "#D62828",
        RodzajZagrozenia.Zalanie => "#1C7ED6",
        _ => "#F59F00"
    };

    // Czas marszu / jazdy: "12 min", "1 godz. 5 min"
    public static string CzasDrogi(this double sekundy)
    {
        var minuty = (int)Math.Max(1, Math.Round(sekundy / 60));
        return minuty < 60 ? $"{minuty} min" : $"{minuty / 60} godz. {minuty % 60} min";
    }

    public static string Predkosc(this double ms) => ms.ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',') + " m/s";

    // ---------- Użytkownicy ----------
    public static string Nazwa(this StatusKonta s) => s switch
    {
        StatusKonta.Aktywne => "Aktywne",
        StatusKonta.Nieaktywne => "Nieaktywne",
        StatusKonta.Duch => "Konto uśpione",
        _ => "Zablokowane"
    };

    public static string Nazwa(this Rola r) => r switch
    {
        Rola.Moderator => "Moderator",
        Rola.Admin => "Administrator",
        _ => "Mieszkaniec"
    };

    // Opis wagi zamiast nicku (inni nie widzą, kto zgłosił)
    public static string Wiarygodnosc(this double waga) => waga switch
    {
        >= 0.45 => "wysoka wiarygodność",
        >= 0.25 => "średnia wiarygodność",
        _ => "niska wiarygodność"
    };

    public static string Inicjal(this string nick) => string.IsNullOrEmpty(nick) ? "?" : nick[..1].ToUpperInvariant();

    // ---------- Liczby i czas ----------
    public static string Liczba(this double wartosc) => wartosc.ToString("0.##", CultureInfo.InvariantCulture).Replace('.', ',');

    // Daty w danych są w UTC – pokazujemy w czasie lokalnym telefonu
    public static string Godzina(this DateTime utc) => utc.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);

    public static string DataIGodzina(this DateTime utc) => utc.ToLocalTime().ToString("dd.MM, HH:mm", CultureInfo.InvariantCulture);

    // "przed chwilą", "12 min temu", "3 godz. temu"
    public static string Temu(this DateTime utc)
    {
        var roznica = DateTime.UtcNow - utc;
        if (roznica.TotalMinutes < 1) return "przed chwilą";
        if (roznica.TotalMinutes < 60) return $"{(int)roznica.TotalMinutes} min temu";
        if (roznica.TotalHours < 24) return $"{(int)roznica.TotalHours} godz. temu";
        if (roznica.TotalDays < 2) return "wczoraj";
        return $"{(int)roznica.TotalDays} dni temu";
    }

    // "za 25 min", "za 3 godz."
    public static string Za(this DateTime utc)
    {
        var roznica = utc - DateTime.UtcNow;
        if (roznica.TotalMinutes <= 0) return "już minął";
        if (roznica.TotalMinutes < 60) return $"za {(int)Math.Ceiling(roznica.TotalMinutes)} min";
        return $"za {(int)roznica.TotalHours} godz.";
    }

    public static string Wspolrzedne(double lat, double lng) =>
        $"{lat.ToString("0.0000", CultureInfo.InvariantCulture)}, {lng.ToString("0.0000", CultureInfo.InvariantCulture)}";

    public static string Metry(this double metry) =>
        metry < 1000 ? $"{Math.Round(metry / 10) * 10:0} m" : $"{(metry / 1000).ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',')} km";

    public static string Rozmiar(this long bajty) =>
        bajty < 1024 * 1024 ? $"{bajty / 1024} KB" : $"{(bajty / 1024.0 / 1024).ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',')} MB";
}
