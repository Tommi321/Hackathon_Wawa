using Tarcza.Wspolne.Modele;

namespace Tarcza.Wspolne.Logika;

// OCHRONA PRYWATNOŚCI (rozdz. 7 specyfikacji). Woła to SERWER przed wysłaniem zdarzenia
// komuś, kto nie jest jego autorem ani moderatorem. Rozmywanie w przeglądarce nic by nie dało:
// dokładne współrzędne i tak byłyby widoczne w odpowiedzi API (F12 → Sieć).
public static class Prywatnosc
{
    public const double KratkaM = 200;
    public const int PromienPrzyblizeniaM = 150;   // koło 150 m przykrywa całą kratkę 200×200 m

    // Przyciąga punkt do środka kratki ~200×200 m. Ten sam punkt zawsze daje tę samą kratkę,
    // więc wielokrotne pobieranie niczego nie zdradza (losowe przesunięcie dałoby się uśrednić).
    public static (double Lat, double Lng) DoKratki(double lat, double lng)
    {
        double krokLat = KratkaM / 111_320.0;
        double latK = (Math.Floor(lat / krokLat) + 0.5) * krokLat;
        double krokLng = KratkaM / (111_320.0 * Math.Cos(latK * Math.PI / 180));
        double lngK = (Math.Floor(lng / krokLng) + 0.5) * krokLng;
        return (latK, lngK);
    }

    public static bool WidziWszystko(Uzytkownik? pytajacy) => pytajacy?.Rola is Rola.Moderator or Rola.Admin;

    // Zmienia PRZEKAZANĄ KOPIĘ zdarzenia (nigdy obiekt z bazy – w EF użyj AsNoTracking).
    public static void Zamaskuj(Zgloszenie z, Kategoria? k, Uzytkownik? pytajacy)
    {
        if (WidziWszystko(pytajacy)) return;
        int? ja = pytajacy?.Id;
        bool autor = z.AutorId == ja;

        // Nicki widzi tylko właściciel – inaczej z historii zgłoszeń dałoby się odtworzyć czyjąś trasę
        // (identyfikatory też – po nich dałoby się powiązać zgłoszenia jednej osoby)
        if (!autor)
        {
            z.AutorNick = "Mieszkaniec";
            z.AutorId = 0;
        }
        foreach (var o in z.Oceny.Where(o => o.UzytkownikId != ja))
        {
            o.UzytkownikNick = "Mieszkaniec";
            o.UzytkownikId = 0;
        }
        foreach (var o in z.Obserwacje.Where(o => o.AutorId != ja))
        {
            o.AutorNick = "Mieszkaniec";
            o.AutorId = 0;
        }

        // Zdjęcia i filmy: inni widzą tylko zaakceptowane
        z.Media = z.Media.Where(m => m.Status == StatusMediow.Zaakceptowane || m.AutorId == ja).ToList();
        foreach (var m in z.Media.Where(m => m.AutorId != ja)) m.AutorId = 0;
        z.LiczbaNaduzyc = 0;

        if (k?.Wrazliwa != true || autor) return;

        // Kategoria wrażliwa (np. osoba potrzebująca pomocy): tylko obszar, bez szczegółów
        (z.Lat, z.Lng) = DoKratki(z.Lat, z.Lng);
        z.Adres = null;
        z.Opis = "";
        z.DokladnoscM = null;
        z.LokalizacjaPrzyblizona = true;
        z.Media.Clear();
        foreach (var o in z.Obserwacje)
        {
            (o.Lat, o.Lng) = DoKratki(o.Lat, o.Lng);
            o.Opis = "";
            o.DokladnoscM = null;
        }

        if (z.Wynik is { } w)
        {
            w.PromienStrefyM = Math.Max(w.PromienStrefyM, PromienPrzyblizeniaM);
            // Odległość od znanego obiektu (np. DPS) pozwoliłaby wyliczyć dokładne miejsce
            w.OdlegloscObiektuM = null;
            w.Uzasadnienie = w.Uzasadnienie
                .Select(u => u.StartsWith("w pobliżu:") ? "w pobliżu obiektu krytycznego – potencjalny wpływ (×1,3)" : u)
                .ToList();
        }
    }
}
