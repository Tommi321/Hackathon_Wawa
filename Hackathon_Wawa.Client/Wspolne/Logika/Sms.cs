using System.Globalization;
using System.Text;
using Tarcza.Wspolne.Modele;

namespace Tarcza.Wspolne.Logika;

// SMS – kanał na klęski żywiołowe: internet nie działa, ale sieć komórkowa jeszcze tak.
//  1) OSTRZEŻENIA: backend wysyła SMS przez bramkę operatora (np. SMSAPI, Twilio) do osób,
//     które potwierdziły numer i włączyły alerty SMS, gdy w ich obszarze jest potwierdzone P1–P2.
//     Niezweryfikowanych zgłoszeń NIE rozsyłamy – troll nie wywoła paniki SMS-em.
//  2) ZGŁOSZENIA: telefon bez internetu wysyła SMS z krótkim kodem na numer bramki,
//     backend go parsuje (ParsujZgloszenie). Gdy wróci internet, ta sama zgłoszenie z kolejki
//     ma to samo IdLokalne, więc nie powstanie duplikat.
// Treść bez polskich znaków (GSM-7): SMS mieści wtedy 160 znaków, a nie 70.
public static class Sms
{
    public const int MaksZnakow = 160;
    public const string Prefiks = "TARCZA";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // ---------- 1) Ostrzeżenia ----------

    public static bool CzyWyslacOstrzezenie(Zgloszenie z, Kategoria? k, WynikOceny w) =>
        k?.PunktPomocy != true
        && k?.Wrazliwa != true   // SMS z miejscem osoby potrzebującej pomocy zdradzałby jej lokalizację
        && z.Status is StatusZgloszenia.Potwierdzone or StatusZgloszenia.Zweryfikowane
        && w.Poziom is PoziomPriorytetu.Krytyczne or PoziomPriorytetu.Pilne;

    // Czy obszar alertów użytkownika styka się ze strefą zdarzenia. Zwraca odległość środka obszaru od krawędzi strefy.
    public static double? OdlegloscOdObszaru(KontoUzytkownika konto, Zgloszenie z, WynikOceny w)
    {
        if (!konto.AlertySms || !konto.TelefonZweryfikowany || konto.ObszarLat is null || konto.ObszarLng is null) return null;
        double doSrodka = Geo.OdlegloscM(konto.ObszarLat.Value, konto.ObszarLng.Value, z.Lat, z.Lng);
        double doKrawedzi = Math.Max(0, doSrodka - w.PromienStrefyM);
        return doKrawedzi <= konto.ObszarPromienKm * 1000 ? doKrawedzi : null;
    }

    public static string TrescOstrzezenia(Zgloszenie z, Kategoria? k, WynikOceny w, double odlegloscM, DateTime czasLokalny)
    {
        string status = z.Status == StatusZgloszenia.Zweryfikowane
            ? "zweryfikowane"
            : $"potwierdza {w.NiezaleznychZrodel} os.";
        string poczatek = $"{Prefiks} P{(int)w.Poziom}: {k?.Nazwa ?? "Zagrozenie"} ({status}).";
        string koniec = $" {czasLokalny.ToString("HH:mm", Inv)}. Omin ten teren. Nie zastepuje 112.";

        string odl = odlegloscM < 100 ? "przy Twoim miejscu" : $"ok. {Km(odlegloscM)} od Twojego miejsca";
        string srodek = string.IsNullOrWhiteSpace(z.Adres) ? $" {odl}." : $" {z.Adres}, {odl}.";

        return Zloz(poczatek, srodek, koniec);
    }

    // ---------- 2) Zgłoszenie SMS-em ----------
    // Format: TARCZA Z <kategoria> <lat> <lng> S<skala> Z<T|N|?> D<dokładność|-> #<8 znaków IdLokalne> <opis>
    // Przykład: TARCZA Z 2 52.19412 21.02311 S2 ZT D25 #7f3a9c1e Woda w piwnicy DPS
    public static string KodZgloszenia(NoweZgloszenie n)
    {
        string zycie = n.ZagrozenieZycia switch { Odpowiedz.Tak => "T", Odpowiedz.Nie => "N", _ => "?" };
        string dokl = n.DokladnoscM?.ToString(Inv) ?? "-";
        string poczatek = $"{Prefiks} Z {n.KategoriaId} {n.Lat.ToString("0.00000", Inv)} {n.Lng.ToString("0.00000", Inv)} S{(int)n.Skala} Z{zycie} D{dokl} #{SkrotId(n.IdLokalne)}";
        string opis = string.IsNullOrWhiteSpace(n.Opis) ? "" : " " + n.Opis.Trim();
        return Zloz(poczatek, opis, "");
    }

    // Backend: webhook bramki SMS wywołuje to z treścią wiadomości. Autora poznaje po numerze nadawcy.
    public static NoweZgloszenie? ParsujZgloszenie(string tresc, int autorId, DateTime terazUtc)
    {
        var czesci = tresc.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (czesci.Length < 9 || !czesci[0].Equals(Prefiks, StringComparison.OrdinalIgnoreCase) || czesci[1] != "Z") return null;

        if (!int.TryParse(czesci[2], Inv, out var kategoria)
            || !double.TryParse(czesci[3], NumberStyles.Float, Inv, out var lat)
            || !double.TryParse(czesci[4], NumberStyles.Float, Inv, out var lng)
            || !czesci[5].StartsWith('S') || !int.TryParse(czesci[5][1..], Inv, out var skala)
            || !czesci[6].StartsWith('Z')
            || !czesci[7].StartsWith('D')
            || !czesci[8].StartsWith('#') || czesci[8].Length != 9)
        {
            return null;
        }
        if (lat is < -90 or > 90 || lng is < -180 or > 180 || !Enum.IsDefined(typeof(Skala), skala)) return null;

        Guid id;
        try { id = IdZeSkrotu(czesci[8][1..]); }
        catch (FormatException) { return null; }

        return new NoweZgloszenie
        {
            IdLokalne = id,
            AutorId = autorId,
            KategoriaId = kategoria,
            Lat = lat,
            Lng = lng,
            Skala = (Skala)skala,
            ZagrozenieZycia = czesci[6][1..] switch { "T" => Odpowiedz.Tak, "N" => Odpowiedz.Nie, _ => Odpowiedz.NieWiem },
            DokladnoscM = int.TryParse(czesci[7][1..], Inv, out var d) ? d : null,
            Opis = string.Join(' ', czesci.Skip(9)),
            DataObserwacji = terazUtc,
            Zrodlo = ZrodloZgloszenia.Sms
        };
    }

    // W SMS-ie mieści się tylko 8 znaków IdLokalne. Backend dopasowuje po nich zgłoszenie
    // tego samego autora, a gdy dotrze pełna wersja z aplikacji – podmienia IdLokalne na pełne.
    public static string SkrotId(Guid id) => id.ToString("N")[..8];

    public static Guid IdZeSkrotu(string skrot) => Guid.ParseExact(skrot.ToLowerInvariant() + new string('0', 24), "N");

    public static bool TenSamSkrot(Guid a, Guid b) => SkrotId(a) == SkrotId(b);

    // ---------- Pomocnicze ----------

    public static string MaskujTelefon(string telefon)
    {
        var cyfry = new string(telefon.Where(char.IsDigit).ToArray());
        return cyfry.Length < 3 ? "***" : $"+48 *** *** {cyfry[^3..]}";
    }

    public static string BezPolskichZnakow(string tekst)
    {
        var sb = new StringBuilder(tekst.Length);
        foreach (var c in tekst)
        {
            sb.Append(c switch
            {
                'ą' => 'a', 'ć' => 'c', 'ę' => 'e', 'ł' => 'l', 'ń' => 'n', 'ó' => 'o', 'ś' => 's', 'ź' => 'z', 'ż' => 'z',
                'Ą' => 'A', 'Ć' => 'C', 'Ę' => 'E', 'Ł' => 'L', 'Ń' => 'N', 'Ó' => 'O', 'Ś' => 'S', 'Ź' => 'Z', 'Ż' => 'Z',
                '–' or '—' => '-', '„' or '”' or '“' => '"', '…' => '.',
                _ => c
            });
        }
        return sb.ToString();
    }

    // Skleja początek + środek + koniec, przycinając środek, żeby zmieścić się w 160 znakach
    private static string Zloz(string poczatek, string srodek, string koniec)
    {
        poczatek = BezPolskichZnakow(poczatek);
        srodek = BezPolskichZnakow(srodek);
        koniec = BezPolskichZnakow(koniec);
        int miejsce = MaksZnakow - poczatek.Length - koniec.Length;
        if (srodek.Length > miejsce) srodek = miejsce > 3 ? srodek[..(miejsce - 3)] + "..." : "";
        var wynik = poczatek + srodek + koniec;
        return wynik.Length > MaksZnakow ? wynik[..MaksZnakow] : wynik;
    }

    private static string Km(double metry) => metry < 1000
        ? $"{Math.Round(metry / 50) * 50:0} m"
        : $"{(metry / 1000).ToString("0.0", Inv).Replace('.', ',')} km";
}
