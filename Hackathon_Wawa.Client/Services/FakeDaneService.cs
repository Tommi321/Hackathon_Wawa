using System.Text.Json;
using Microsoft.JSInterop;
using Tarcza.Wspolne.Logika;
using Tarcza.Wspolne.Modele;

namespace Tarcza.Services;

// SYMULOWANY SERWER w pamięci przeglądarki – scenariusz "blackout i ulewa w Warszawie".
// Zachowuje się tak, jak powinien backend: liczy statusy i oceny (OcenaZgloszen), dołącza
// podobne zgłoszenia do jednego zdarzenia, pilnuje idempotencji, maskuje dane wrażliwe
// (Prywatnosc), prowadzi audyt i "bramkę SMS". To żywa specyfikacja dla kolegów z backendu.
// Liczby w danych odtwarzają przykłady ze specyfikacji (zalany DPS 20,28 → P1, blackout 6,8 → P3,
// blackout przy szpitalu 10,2 → P2, drzewo → P4). Po odświeżeniu strony dane wracają do początku.
public class FakeDaneService : IDaneService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IJSRuntime _js;
    private readonly Tozsamosc _tozsamosc;
    private readonly List<Kategoria> _kategorie;
    private readonly List<ObiektKrytyczny> _obiekty;
    private readonly List<Uzytkownik> _uzytkownicy;
    private readonly List<Zgloszenie> _zgloszenia = new();
    private readonly Dictionary<int, KontoUzytkownika> _konta = new();
    private readonly Dictionary<int, (string Telefon, string Kod)> _kody = new();
    private readonly List<ZgloszenieNaduzycia> _naduzycia = new();
    private readonly HashSet<Guid> _idNaduzyc = new();
    private readonly List<WpisAudytu> _audyt = new();
    private readonly List<SmsWychodzacy> _sms = new();
    private readonly Dictionary<(int Uzytkownik, int Zgloszenie), PoziomPriorytetu> _wyslaneSms = new();
    private int _idZgloszenia = 1, _idOceny = 1, _idObserwacji = 1, _idMediow = 1, _idNaduzycia = 1, _idAudytu = 1, _idSms = 1;

    public event Action<IReadOnlyList<SmsWychodzacy>>? SmsWyslane;

    public DateTime? DaneZ => DateTime.UtcNow;

    public bool BramkaSmsDemo => true;

    public FakeDaneService(IJSRuntime js, Tozsamosc tozsamosc)
    {
        _js = js;
        _tozsamosc = tozsamosc;
        var teraz = DateTime.UtcNow;

        // Wagi = Base Weight ze specyfikacji.
        // NumerSluzby/NazwaSluzby/WskazowkaSluzby: gdzie jeszcze zgłosić (karta w formularzu). Numery ogólnopolskie:
        // 112 alarmowy, 991 pogotowie energetyczne, 992 gazowe, 994 wodno-kanalizacyjne, 986 straż miejska.
        _kategorie =
        [
            new() { Id = 1, Zagrozenie = RodzajZagrozenia.Pozar, Nazwa = "Pożar", Ikona = "bi-fire", WagaBazowa = 10, CzasWaznosciMin = 180, PromienStrefyM = 150,
                    NumerSluzby = "112", NazwaSluzby = "numer alarmowy",
                    WskazowkaSluzby = "Alerto nie wzywa straży. Zadzwoń, nawet jeśli myślisz, że ktoś już to zrobił." },
            new() { Id = 2, Zagrozenie = RodzajZagrozenia.Zalanie, Nazwa = "Podtopienie / powódź", Ikona = "bi-water", WagaBazowa = 8, CzasWaznosciMin = 360, PromienStrefyM = 250,
                    NumerSluzby = "112", NazwaSluzby = "numer alarmowy",
                    WskazowkaSluzby = "Gdy woda zagraża ludziom albo budynkom. Nie wchodź do płynącej wody i nie wjeżdżaj na zalaną drogę." },
            new() { Id = 3, Zagrozenie = RodzajZagrozenia.Statyczne, Nazwa = "Zawalenie", Ikona = "bi-building-x", WagaBazowa = 12, CzasWaznosciMin = 720, PromienStrefyM = 100,
                    NumerSluzby = "112", NazwaSluzby = "numer alarmowy",
                    WskazowkaSluzby = "Nie wchodź do uszkodzonego budynku – może się dalej osuwać." },
            new() { Id = 4, Zagrozenie = RodzajZagrozenia.Chemiczne, Nazwa = "Zagrożenie chemiczne / gaz", Ikona = "bi-exclamation-triangle", WagaBazowa = 10, CzasWaznosciMin = 180, PromienStrefyM = 400,
                    NumerSluzby = "992", NazwaSluzby = "pogotowie gazowe",
                    WskazowkaSluzby = "Czujesz gaz: nie włączaj światła ani urządzeń, wyjdź i zadzwoń z zewnątrz. Chemikalia albo ktoś źle się czuje: 112." },
            new() { Id = 5, Nazwa = "Niebezpieczna pogoda", Ikona = "bi-cloud-lightning-rain", WagaBazowa = 5, CzasWaznosciMin = 240, PromienStrefyM = 1000 },
            new() { Id = 6, Nazwa = "Osoba potrzebuje pomocy", Ikona = "bi-person-exclamation", WagaBazowa = 8, CzasWaznosciMin = 120, PromienStrefyM = 150, Wrazliwa = true,
                    NumerSluzby = "112", NazwaSluzby = "numer alarmowy",
                    WskazowkaSluzby = "Ktoś jest ranny, nieprzytomny albo w niebezpieczeństwie? Zadzwoń i zostań przy nim, jeśli to bezpieczne." },
            new() { Id = 7, Nazwa = "Awaria prądu", Ikona = "bi-lightning-charge", WagaBazowa = 4, CzasWaznosciMin = 480, PromienStrefyM = 500,
                    NumerSluzby = "991", NazwaSluzby = "pogotowie energetyczne",
                    WskazowkaSluzby = "Połączy Cię z operatorem sieci w Twojej okolicy. Zerwana linia albo iskrzenie: trzymaj się z daleka i dzwoń na 112." },
            new() { Id = 8, Nazwa = "Awaria wody", Ikona = "bi-droplet-half", WagaBazowa = 5, CzasWaznosciMin = 480, PromienStrefyM = 500,
                    NumerSluzby = "994", NazwaSluzby = "pogotowie wodno-kanalizacyjne",
                    WskazowkaSluzby = "Pęknięta rura, brak wody albo wybijająca studzienka." },
            new() { Id = 9, Nazwa = "Awaria łączności", Ikona = "bi-reception-0", WagaBazowa = 4, CzasWaznosciMin = 480, PromienStrefyM = 800,
                    WskazowkaSluzby = "Telefon pokazuje „Tylko połączenia alarmowe”? Numer 112 i tak zadziała – przez sieć innego operatora." },
            new() { Id = 10, Zagrozenie = RodzajZagrozenia.Statyczne, Nazwa = "Zablokowana droga", Ikona = "bi-cone-striped", WagaBazowa = 3, CzasWaznosciMin = 240, PromienStrefyM = 60,
                    NumerSluzby = "986", NazwaSluzby = "straż miejska",
                    WskazowkaSluzby = "Wypadek albo ktoś ranny: 112. Przeszkoda na drodze krajowej: infolinia GDDKiA 19 111." },
            new() { Id = 11, Zagrozenie = RodzajZagrozenia.Statyczne, Nazwa = "Powalone drzewo", Ikona = "bi-tree", WagaBazowa = 2, CzasWaznosciMin = 360, PromienStrefyM = 40,
                    NumerSluzby = "986", NazwaSluzby = "straż miejska",
                    WskazowkaSluzby = "Drzewo zerwało linię, blokuje drogę albo kogoś przygniotło: 112." },
            new() { Id = 12, Nazwa = "Drobne uszkodzenia", Ikona = "bi-tools", WagaBazowa = 1, CzasWaznosciMin = 360, PromienStrefyM = 30,
                    NumerSluzby = "986", NazwaSluzby = "straż miejska",
                    WskazowkaSluzby = "Np. dziura w jezdni, zepsuta latarnia albo uszkodzony znak. Tam, gdzie nie ma straży miejskiej – urząd gminy." },
            new() { Id = 13, Nazwa = "Punkt pomocy / ewakuacji", Ikona = "bi-life-preserver", WagaBazowa = 0, CzasWaznosciMin = 720, PromienStrefyM = 30, PunktPomocy = true },
            new() { Id = 15, Nazwa = "Strzelanina", Ikona = "bi-exclamation-octagon-fill", WagaBazowa = 15, CzasWaznosciMin = 60,
                    Zagrozenie = RodzajZagrozenia.Statyczne, PromienStrefyM = 150 },
            new() { Id = 16, Nazwa = "Podejrzane zachowanie", Ikona = "bi-person-exclamation", WagaBazowa = 3, CzasWaznosciMin = 45,
                    Zagrozenie = RodzajZagrozenia.Brak, PromienStrefyM = 50 }
        ];

        // Współrzędne przybliżone – dane przykładowe do demo
        _obiekty =
        [
            new() { Id = 1, Nazwa = "Szpital Praski", Typ = TypObiektu.Szpital, Lat = 52.2523, Lng = 21.0396 },
            new() { Id = 2, Nazwa = "Szpital Bielański", Typ = TypObiektu.Szpital, Lat = 52.2903, Lng = 20.9476 },
            new() { Id = 3, Nazwa = "Szpital Wolski", Typ = TypObiektu.Szpital, Lat = 52.2314, Lng = 20.9594 },
            new() { Id = 4, Nazwa = "Szpital Grochowski", Typ = TypObiektu.Szpital, Lat = 52.2433, Lng = 21.1049 },
            new() { Id = 5, Nazwa = "Szpital MSWiA (Wołoska)", Typ = TypObiektu.Szpital, Lat = 52.2027, Lng = 21.0002 },
            new() { Id = 6, Nazwa = "DPS Mokotów", Typ = TypObiektu.Dps, Lat = 52.1940, Lng = 21.0230 },
            new() { Id = 7, Nazwa = "DPS Bemowo", Typ = TypObiektu.Dps, Lat = 52.2440, Lng = 20.9100 },
            new() { Id = 8, Nazwa = "Szkoła Podstawowa – Kabaty", Typ = TypObiektu.Szkola, Lat = 52.1330, Lng = 21.0620 },
            new() { Id = 9, Nazwa = "Punkt schronienia – Stadion Narodowy", Typ = TypObiektu.Schron, Lat = 52.2395, Lng = 21.0458 },
            new() { Id = 10, Nazwa = "Punkt wody oligoceńskiej – Pole Mokotowskie", Typ = TypObiektu.PunktWody, Lat = 52.2133, Lng = 21.0010 },
            // Chroniona infrastruktura: liczy się do priorytetu, ale nie ma jej na publicznej mapie
            new() { Id = 11, Nazwa = "Stacja Filtrów (wodociągi)", Typ = TypObiektu.Wodociagi, Lat = 52.2225, Lng = 21.0005, Publiczny = false }
        ];

        _uzytkownicy =
        [
            new() { Id = 1, Nick = "Ania_K", PunktyWiarygodnosci = 82, Zweryfikowany = true, DataRejestracji = teraz.AddDays(-700), OstatniaAktywnosc = teraz.AddMinutes(-10) },
            new() { Id = 2, Nick = "Michal_W", PunktyWiarygodnosci = 64, Zweryfikowany = true, DataRejestracji = teraz.AddDays(-400), OstatniaAktywnosc = teraz.AddMinutes(-3) },
            new() { Id = 3, Nick = "Ola_P", PunktyWiarygodnosci = 71, Zweryfikowany = true, DataRejestracji = teraz.AddDays(-300), OstatniaAktywnosc = teraz.AddMinutes(-4) },
            new() { Id = 4, Nick = "Kuba_Z", PunktyWiarygodnosci = 45, Zweryfikowany = false, DataRejestracji = teraz.AddDays(-120), OstatniaAktywnosc = teraz.AddMinutes(-8) },
            new() { Id = 5, Nick = "Marta_S", PunktyWiarygodnosci = 90, Zweryfikowany = true, DataRejestracji = teraz.AddDays(-900), OstatniaAktywnosc = teraz.AddMinutes(-5) },
            // Świeże, niezweryfikowane konto – wrzuca fałszywkę
            new() { Id = 6, Nick = "nowy_user_2931", PunktyWiarygodnosci = 50, Zweryfikowany = false, DataRejestracji = teraz.AddDays(-1), OstatniaAktywnosc = teraz.AddMinutes(-8) },
            // Konto duch: istnieje od dawna, nic nie robiło przez 4 miesiące (możliwe przejęcie)
            new() { Id = 7, Nick = "konto_uspione", PunktyWiarygodnosci = 55, Zweryfikowany = true, Status = StatusKonta.Duch, DataRejestracji = teraz.AddDays(-600), OstatniaAktywnosc = teraz.AddDays(-120) },
            new() { Id = 8, Nick = "Moderator", Rola = Rola.Moderator, PunktyWiarygodnosci = 100, Zweryfikowany = true, DataRejestracji = teraz.AddDays(-30), OstatniaAktywnosc = teraz.AddMinutes(-1) },
            new() { Id = 9, Nick = "Admin", Rola = Rola.Admin, PunktyWiarygodnosci = 100, Zweryfikowany = true, DataRejestracji = teraz.AddDays(-30), OstatniaAktywnosc = teraz.AddHours(-2) },
            // Niska wiarygodność po wcześniejszym fałszywym alarmie
            new() { Id = 10, Nick = "Tomek_R", PunktyWiarygodnosci = 30, Zweryfikowany = true, DataRejestracji = teraz.AddDays(-200), OstatniaAktywnosc = teraz.AddMinutes(-10) }
        ];
        // "Farma kont": 5 kont założonych wczoraj, które razem potwierdzają fałszywkę.
        // Mają potwierdzoną tożsamość (np. "słupy" – osoby, które pożyczyły swoje dane),
        // więc weryfikacja ich nie zatrzymała. Zatrzymuje je limit nowych kont i ryzyko manipulacji.
        for (int i = 0; i < 5; i++)
        {
            _uzytkownicy.Add(new() { Id = 11 + i, Nick = $"nowe_konto_{51 + i}", PunktyWiarygodnosci = 50, Zweryfikowany = false, DataRejestracji = teraz.AddHours(-30 + i), OstatniaAktywnosc = teraz.AddMinutes(-7) });
        }

        // Wszyscy powyżej potwierdzili tożsamość przy rejestracji (bez tego nie mogliby nic zgłosić)
        foreach (var u in _uzytkownicy)
        {
            u.TozsamoscPotwierdzona = true;
            u.MetodaWeryfikacji = u.Id % 3 == 0 ? MetodaWeryfikacji.Bank : MetodaWeryfikacji.MObywatel;
            u.DataWeryfikacji = u.DataRejestracji;
        }

        // DEMO: świeże konto bez potwierdzonej tożsamości – widzi mapę i alerty, ale nie może zgłaszać
        _uzytkownicy.Add(new() { Id = 16, Nick = "nowa_osoba", PunktyWiarygodnosci = 50, DataRejestracji = teraz.AddMinutes(-2), OstatniaAktywnosc = teraz.AddMinutes(-1) });

        // Numery i alerty SMS (numery tylko w pamięci serwera; na zewnątrz zamaskowane)
        DodajKonto(1, "500100118", true, 52.2297, 21.0122, 3);    // Ania – Śródmieście
        DodajKonto(2, "500200412", true, 52.1990, 21.0250, 2);    // Michał – Mokotów (obok DPS-u)
        DodajKonto(3, "500300507", false, null, null, 2);
        DodajKonto(5, "500500734", true, 52.2450, 21.0700, 3);    // Marta – Praga
        DodajKonto(10, "500600221", false, null, null, 2);

        Zasiej(teraz);
    }

    // ================= ZDARZENIA =================

    public Task<List<Kategoria>> PobierzKategorieAsync() => Task.FromResult(Klon(_kategorie));

    public Task<List<ObiektKrytyczny>> PobierzObiektyAsync() => Task.FromResult(Klon(_obiekty));

    public Task<List<Zgloszenie>> PobierzZgloszeniaAsync()
    {
        var teraz = DateTime.UtcNow;
        _zgloszenia.ForEach(z => Przelicz(z, teraz));
        return Task.FromResult(_zgloszenia.Select(DlaPytajacego).ToList());
    }

    public Task<Zgloszenie?> PobierzZgloszenieAsync(int id)
    {
        var z = _zgloszenia.FirstOrDefault(x => x.Id == id);
        if (z is null) return Task.FromResult<Zgloszenie?>(null);
        Przelicz(z, DateTime.UtcNow);
        return Task.FromResult<Zgloszenie?>(DlaPytajacego(z));
    }

    public Task<WynikWyslania> DodajZgloszenieAsync(NoweZgloszenie nowe)
    {
        var teraz = DateTime.UtcNow;
        var autor = Uzytkownik(nowe.AutorId);
        WymagajTozsamosci(autor);
        var kategoria = _kategorie.FirstOrDefault(k => k.Id == nowe.KategoriaId)
            ?? throw new InvalidOperationException("Nieznana kategoria.");
        if (nowe.Lat is < -90 or > 90 || nowe.Lng is < -180 or > 180 || (nowe.Lat == 0 && nowe.Lng == 0))
            throw new InvalidOperationException("Nieprawidłowa lokalizacja.");

        // 1. Idempotencja: to samo IdLokalne = to samo zgłoszenie wysłane drugi raz
        var juz = _zgloszenia.FirstOrDefault(z => z.IdLokalne == nowe.IdLokalne || z.Obserwacje.Any(o => o.IdLokalne == nowe.IdLokalne));
        if (juz is not null) return Wynik(juz, powtorzone: true);

        // 2. To samo zgłoszenie dotarło wcześniej SMS-em (SMS ma tylko 8 znaków IdLokalne)
        var zSms = _zgloszenia.FirstOrDefault(z => z.Zrodlo == ZrodloZgloszenia.Sms && z.AutorId == autor.Id && Sms.TenSamSkrot(z.IdLokalne, nowe.IdLokalne));
        if (zSms is not null)
        {
            zSms.IdLokalne = nowe.IdLokalne;
            if (nowe.Opis.Length > zSms.Opis.Length) zSms.Opis = nowe.Opis.Trim();
            zSms.Adres ??= Pusty(nowe.Adres);
            zSms.DokladnoscM ??= nowe.DokladnoscM;
            zSms.DataAktualizacji = teraz;
            Przelicz(zSms, teraz);
            return Wynik(zSms, powtorzone: true);
        }
        var oSms = _zgloszenia.SelectMany(z => z.Obserwacje.Select(o => (z, o)))
            .FirstOrDefault(x => x.o.Zrodlo == ZrodloZgloszenia.Sms && x.o.AutorId == autor.Id && Sms.TenSamSkrot(x.o.IdLokalne, nowe.IdLokalne));
        if (oSms.o is not null)
        {
            oSms.o.IdLokalne = nowe.IdLokalne;
            if (nowe.Opis.Length > oSms.o.Opis.Length) oSms.o.Opis = nowe.Opis.Trim();
            return Wynik(oSms.z, powtorzone: true);
        }

        // 3. Agregacja: to samo miejsce i kategoria → nowa obserwacja istniejącego zdarzenia
        var podobne = OcenaZgloszen.ZnajdzPodobne(nowe.KategoriaId, nowe.Lat, nowe.Lng, _zgloszenia).FirstOrDefault();
        if (podobne is not null)
        {
            podobne.Obserwacje.Add(new Obserwacja
            {
                Id = _idObserwacji++,
                ZgloszenieId = podobne.Id,
                IdLokalne = nowe.IdLokalne,
                Zrodlo = nowe.Zrodlo,
                AutorId = autor.Id,
                AutorNick = autor.Nick,
                WagaAutora = OcenaZgloszen.WagaGlosu(autor, teraz),
                ZNowegoKonta = OcenaZgloszen.CzyNoweKonto(autor, teraz),
                Opis = nowe.Opis.Trim(),
                Lat = nowe.Lat,
                Lng = nowe.Lng,
                DokladnoscM = nowe.DokladnoscM,
                Skala = nowe.Skala,
                DataObserwacji = nowe.DataObserwacji,
                DataOdebrania = teraz
            });
            podobne.WygasaO = OcenaZgloszen.PrzedluzWaznosc(podobne, kategoria, teraz);
            podobne.DataAktualizacji = teraz;
            Aktywnosc(autor, teraz);
            Przelicz(podobne, teraz);
            return Wynik(podobne, dolaczono: true);
        }

        // 4. Nowe zdarzenie
        var z = new Zgloszenie
        {
            Id = _idZgloszenia++,
            IdLokalne = nowe.IdLokalne,
            Zrodlo = nowe.Zrodlo,
            AutorId = autor.Id,
            AutorNick = autor.Nick,
            WagaAutora = OcenaZgloszen.WagaGlosu(autor, teraz),
            AutorNoweKonto = OcenaZgloszen.CzyNoweKonto(autor, teraz),
            KategoriaId = kategoria.Id,
            Opis = nowe.Opis.Trim(),
            Adres = Pusty(nowe.Adres),
            Lat = nowe.Lat,
            Lng = nowe.Lng,
            DokladnoscM = nowe.DokladnoscM,
            Skala = nowe.Skala,
            ZagrozenieZycia = nowe.ZagrozenieZycia,
            DataObserwacji = nowe.DataObserwacji,
            DataOdebrania = teraz,
            DataAktualizacji = teraz,
            WygasaO = OcenaZgloszen.CzasWygasniecia(teraz, kategoria)   // zegar serwera
        };
        _zgloszenia.Add(z);
        Aktywnosc(autor, teraz);
        Przelicz(z, teraz);
        return Wynik(z);
    }

    public Task<Zgloszenie> OcenAsync(int zgloszenieId, NowaOcena ocena)
    {
        var teraz = DateTime.UtcNow;
        var z = Zdarzenie(zgloszenieId);
        var u = Uzytkownik(ocena.UzytkownikId);
        WymagajTozsamosci(u);

        // Idempotencja: ten sam głos wysłany drugi raz
        if (z.Oceny.Any(o => o.IdLokalne == ocena.IdLokalne)) return Task.FromResult(DlaPytajacego(z));

        if (z.AutorId == u.Id) throw new InvalidOperationException("Nie można oceniać własnego zgłoszenia.");
        if (!OcenaZgloszen.CzyOtwarte(z.Status)) throw new InvalidOperationException("To zdarzenie jest już zamknięte.");

        // Jeden AKTYWNY głos na osobę: nowy zastępuje poprzedni
        z.Oceny.RemoveAll(o => o.UzytkownikId == u.Id);
        z.Oceny.Add(new Ocena
        {
            Id = _idOceny++,
            ZgloszenieId = z.Id,
            IdLokalne = ocena.IdLokalne,
            UzytkownikId = u.Id,
            UzytkownikNick = u.Nick,
            CzyPotwierdza = ocena.CzyPotwierdza,
            Zmiana = ocena.CzyPotwierdza ? ocena.Zmiana : null,
            WagaGlosu = OcenaZgloszen.WagaGlosu(u, teraz),
            ZNowegoKonta = OcenaZgloszen.CzyNoweKonto(u, teraz),
            Data = teraz
        });

        if (ocena.CzyPotwierdza) z.WygasaO = OcenaZgloszen.PrzedluzWaznosc(z, Kategoria(z.KategoriaId), teraz);
        z.DataAktualizacji = teraz;
        Aktywnosc(u, teraz);
        Przelicz(z, teraz);
        return Task.FromResult(DlaPytajacego(z));
    }

    public async Task<Media> DodajMediaAsync(int zgloszenieId, Guid idLokalne, PlikLokalny plik)
    {
        var teraz = DateTime.UtcNow;
        var z = Zdarzenie(zgloszenieId);
        var juz = z.Media.FirstOrDefault(m => m.IdLokalne == idLokalne);
        if (juz is not null) return Klon(juz);

        var autor = Uzytkownik(_tozsamosc.Id ?? z.AutorId);
        WymagajTozsamosci(autor);
        string url;
        try { url = await _js.InvokeAsync<string>("tarcza.media.url", plik.Klucz); }
        catch (JSException) { url = ""; }
        if (string.IsNullOrEmpty(url)) throw new InvalidOperationException("Plik zniknął z pamięci telefonu.");

        var m = new Media
        {
            Id = _idMediow++,
            ZgloszenieId = z.Id,
            IdLokalne = idLokalne,
            AutorId = autor.Id,
            Typ = plik.Typ,
            Url = url,
            MiniaturaUrl = plik.Miniatura,
            RozmiarB = plik.RozmiarB,
            CzasTrwaniaS = plik.CzasTrwaniaS,
            DataDodania = teraz,
            // Media od zaufanych kont od razu widoczne, od pozostałych czekają na moderatora
            Status = autor.Zweryfikowany && autor.PunktyWiarygodnosci >= 60 || autor.Rola != Rola.Mieszkaniec
                ? StatusMediow.Zaakceptowane
                : StatusMediow.Oczekuje
        };
        z.Media.Add(m);
        z.DataAktualizacji = teraz;
        return Klon(m);
    }

    public Task ZglosNaduzycieAsync(int zgloszenieId, NoweNaduzycie n)
    {
        var z = Zdarzenie(zgloszenieId);
        var u = Uzytkownik(n.UzytkownikId);
        WymagajTozsamosci(u);
        if (!_idNaduzyc.Add(n.IdLokalne)) return Task.CompletedTask;   // idempotencja

        _naduzycia.Add(new ZgloszenieNaduzycia
        {
            Id = _idNaduzycia++,
            ZgloszenieId = z.Id,
            UzytkownikId = u.Id,
            UzytkownikNick = u.Nick,
            Powod = n.Powod,
            Opis = n.Opis,
            MediaId = n.MediaId,
            Data = DateTime.UtcNow
        });
        z.LiczbaNaduzyc++;
        return Task.CompletedTask;
    }

    public Task<Zgloszenie> ModerujAsync(int zgloszenieId, DecyzjaModeratora d)
    {
        var teraz = DateTime.UtcNow;
        var z = Zdarzenie(zgloszenieId);
        var u = Uzytkownik(d.UzytkownikId);
        if (u.Rola is not (Rola.Moderator or Rola.Admin))
            throw new UnauthorizedAccessException("Tylko moderator może weryfikować zdarzenia.");

        var zmiany = new List<string>();

        if (d.Status is { } status)
        {
            if (status is StatusZgloszenia.Zweryfikowane or StatusZgloszenia.Rozwiazane or StatusZgloszenia.Falszywe)
            {
                // Punkty tylko przy PIERWSZEJ decyzji
                if (z.ZweryfikowalId is null)
                {
                    foreach (var p in OcenaZgloszen.PunktyPoDecyzji(z, status))
                    {
                        var kto = _uzytkownicy.FirstOrDefault(x => x.Id == p.UzytkownikId);
                        if (kto is not null && kto.Rola == Rola.Mieszkaniec)
                            kto.PunktyWiarygodnosci = OcenaZgloszen.NowePunkty(kto.PunktyWiarygodnosci, p.Zmiana);
                    }
                    zmiany.Add("przyznano punkty wiarygodności");
                }
                z.Decyzja = status;
                z.ZweryfikowalId ??= u.Id;
                if (status == StatusZgloszenia.Zweryfikowane)
                    z.WygasaO = OcenaZgloszen.PrzedluzWaznosc(z, Kategoria(z.KategoriaId), teraz);
                zmiany.Insert(0, $"decyzja: {status}");
            }
            else if (status == StatusZgloszenia.Niezweryfikowane)
            {
                z.Decyzja = null;
                zmiany.Insert(0, "cofnięto decyzję (punkty zostają – korekta ręczna)");
            }
        }
        if (d.Skala is { } skala && skala != z.Skala) { zmiany.Add($"zasięg: {z.Skala} → {skala}"); z.Skala = skala; }
        if (d.Wplyw is { } wplyw && wplyw != z.OcenaWplywu) { zmiany.Add($"wpływ na obiekt: {wplyw}"); z.OcenaWplywu = wplyw; }
        if (d.Trend is { } trend && trend != z.OcenaTrendu) { zmiany.Add($"trend: {trend}"); z.OcenaTrendu = trend; }
        if (d.MediaId is { } mediaId && d.StatusMediow is { } sm)
        {
            var m = z.Media.FirstOrDefault(x => x.Id == mediaId);
            if (m is not null) { m.Status = sm; zmiany.Add($"media #{mediaId}: {sm}"); }
        }

        if (zmiany.Count > 0)
        {
            Audyt(u, "Moderacja zdarzenia", z.Id, string.Join("; ", zmiany) + (string.IsNullOrWhiteSpace(d.Notatka) ? "" : $" – {d.Notatka}"));
            z.DataAktualizacji = teraz;
        }
        Aktywnosc(u, teraz);
        Przelicz(z, teraz);
        return Task.FromResult(DlaPytajacego(z));
    }

    public Task<List<Uzytkownik>> PobierzUzytkownikowAsync()
    {
        var teraz = DateTime.UtcNow;
        foreach (var u in _uzytkownicy) u.Status = OcenaZgloszen.WyliczStatusKonta(u, teraz);
        return Task.FromResult(Klon(_uzytkownicy));
    }

    public Task<PanelModeracji> PobierzModeracjeAsync()
    {
        var ja = _uzytkownicy.FirstOrDefault(u => u.Id == _tozsamosc.Id);
        if (!Prywatnosc.WidziWszystko(ja)) throw new UnauthorizedAccessException("Tylko dla moderatorów.");
        return Task.FromResult(new PanelModeracji
        {
            Naduzycia = Klon(_naduzycia.OrderByDescending(n => n.Data).ToList()),
            Audyt = Klon(_audyt.OrderByDescending(a => a.Data).ToList()),
            Sms = Klon(_sms.OrderByDescending(s => s.Data).ToList())
        });
    }

    // ================= KONTO I SMS =================

    public Task<KontoUzytkownika> PobierzKontoAsync()
    {
        int id = _tozsamosc.Id ?? 0;
        return Task.FromResult(KontoDla(id));
    }

    // Prawdziwy backend: przekierowanie do login.gov.pl (Węzeł Krajowy), po powrocie zapis wyniku.
    // Demo: od razu "potwierdzamy" – bez prawdziwych danych osobowych.
    public Task<WynikWeryfikacji> PotwierdzTozsamoscAsync(MetodaWeryfikacji metoda)
    {
        int id = _tozsamosc.Id ?? throw new InvalidOperationException("Brak użytkownika.");
        if (metoda == MetodaWeryfikacji.Brak) throw new InvalidOperationException("Wybierz sposób potwierdzenia.");
        var u = Uzytkownik(id);
        if (u.Status == StatusKonta.Zablokowane) throw new InvalidOperationException("Konto zablokowane przez moderatora.");
        bool ponownie = u.TozsamoscPotwierdzona;
        u.TozsamoscPotwierdzona = true;
        u.MetodaWeryfikacji = metoda;
        u.DataWeryfikacji = DateTime.UtcNow;
        Audyt(u, ponownie ? "Ponownie potwierdzono tożsamość" : "Potwierdzono tożsamość", null,
            $"metoda: {metoda} (zapisano tylko znacznik i skrót – bez danych osobowych)");
        return Task.FromResult(new WynikWeryfikacji { Konto = KontoDla(id) });
    }

    private KontoUzytkownika KontoDla(int id)
    {
        var konto = Klon(_konta.GetValueOrDefault(id) ?? new KontoUzytkownika { UzytkownikId = id });
        if (_uzytkownicy.FirstOrDefault(u => u.Id == id) is { } u)
        {
            konto.TozsamoscPotwierdzona = u.TozsamoscPotwierdzona;
            konto.MetodaWeryfikacji = u.MetodaWeryfikacji;
            konto.DataWeryfikacji = u.DataWeryfikacji;
        }
        return konto;
    }

    private static void WymagajTozsamosci(Uzytkownik u)
    {
        if (OcenaZgloszen.PowodBlokadyZglaszania(u) is { } powod) throw new InvalidOperationException(powod);
    }

    public Task<string?> WyslijKodSmsAsync(string telefon)
    {
        int id = _tozsamosc.Id ?? throw new InvalidOperationException("Brak użytkownika.");
        var cyfry = new string(telefon.Where(char.IsDigit).ToArray());
        if (cyfry.StartsWith("48") && cyfry.Length == 11) cyfry = cyfry[2..];
        if (cyfry.Length != 9) throw new InvalidOperationException("Podaj 9-cyfrowy numer telefonu.");
        if (_konta.Any(k => k.Key != id && k.Value.TelefonZweryfikowany && _kody.GetValueOrDefault(k.Key).Telefon == cyfry))
            throw new InvalidOperationException("Ten numer jest już przypisany do innego konta.");

        var kod = Random.Shared.Next(100000, 999999).ToString();
        _kody[id] = (cyfry, kod);
        return Task.FromResult<string?>(kod);   // w prawdziwym systemie kod idzie SMS-em, a nie do przeglądarki
    }

    public Task<KontoUzytkownika> PotwierdzKodSmsAsync(string kod)
    {
        int id = _tozsamosc.Id ?? throw new InvalidOperationException("Brak użytkownika.");
        if (!_kody.TryGetValue(id, out var k) || k.Kod != kod.Trim())
            throw new InvalidOperationException("Nieprawidłowy kod.");

        var konto = _konta.GetValueOrDefault(id) ?? new KontoUzytkownika { UzytkownikId = id };
        konto.Telefon = Sms.MaskujTelefon(k.Telefon);
        konto.TelefonZweryfikowany = true;
        _konta[id] = konto;
        var u = Uzytkownik(id);
        u.Zweryfikowany = true;
        Audyt(u, "Potwierdzono numer telefonu", null, konto.Telefon);
        return Task.FromResult(Klon(konto));
    }

    public Task<KontoUzytkownika> ZapiszAlertyAsync(UstawieniaAlertow s)
    {
        int id = _tozsamosc.Id ?? throw new InvalidOperationException("Brak użytkownika.");
        var konto = _konta.GetValueOrDefault(id) ?? new KontoUzytkownika { UzytkownikId = id };
        if (s.AlertySms && !konto.TelefonZweryfikowany) throw new InvalidOperationException("Najpierw potwierdź numer telefonu.");
        if (s.AlertySms && (s.ObszarLat is null || s.ObszarLng is null)) throw new InvalidOperationException("Wybierz obszar alertów.");

        konto.AlertySms = s.AlertySms;
        konto.ObszarLat = s.ObszarLat;
        konto.ObszarLng = s.ObszarLng;
        konto.ObszarPromienKm = Math.Clamp(s.ObszarPromienKm, 0.5, 10);
        _konta[id] = konto;

        // Po włączeniu alertów od razu dostajesz SMS o już trwających poważnych zagrożeniach w obszarze
        var teraz = DateTime.UtcNow;
        var nowe = new List<SmsWychodzacy>();
        foreach (var z in _zgloszenia)
        {
            Przelicz(z, teraz, rozsylajSms: false);
            nowe.AddRange(RozeslijSms(z, tylkoDla: id));
        }
        if (nowe.Count > 0) SmsWyslane?.Invoke(nowe);
        return Task.FromResult(Klon(konto));
    }

    public Task<WynikWyslania> OdbierzSmsDemoAsync(string tresc)
    {
        int id = _tozsamosc.Id ?? throw new InvalidOperationException("Brak użytkownika.");
        var nowe = Sms.ParsujZgloszenie(tresc, id, DateTime.UtcNow)
            ?? throw new InvalidOperationException("Bramka nie rozpoznała SMS-a.");
        Audyt(Uzytkownik(id), "Zgłoszenie odebrane SMS-em", null, tresc);
        return DodajZgloszenieAsync(nowe);
    }

    // ================= LOGIKA "SERWERA" =================

    // Po każdej zmianie: status → ocena → ewentualne SMS-y
    private void Przelicz(Zgloszenie z, DateTime teraz, bool rozsylajSms = true)
    {
        var k = Kategoria(z.KategoriaId);
        OcenaZgloszen.AktualizujStatus(z, k, teraz);
        z.Wynik = OcenaZgloszen.Ocen(z, k, _obiekty, teraz);
        if (rozsylajSms)
        {
            var wyslane = RozeslijSms(z);
            if (wyslane.Count > 0) SmsWyslane?.Invoke(wyslane);
        }
    }

    // Bramka SMS: potwierdzone P1–P2 → SMS do osób z alertami w obszarze.
    // Bez powtórzeń; ponownie tylko gdy poziom wzrośnie (istotna zmiana).
    private List<SmsWychodzacy> RozeslijSms(Zgloszenie z, int? tylkoDla = null)
    {
        var wyslane = new List<SmsWychodzacy>();
        var k = Kategoria(z.KategoriaId);
        if (z.Wynik is not { } w || !Sms.CzyWyslacOstrzezenie(z, k, w)) return wyslane;

        foreach (var konto in _konta.Values.Where(x => tylkoDla is null || x.UzytkownikId == tylkoDla))
        {
            if (konto.UzytkownikId == z.AutorId) continue;
            if (Sms.OdlegloscOdObszaru(konto, z, w) is not { } odleglosc) continue;
            var klucz = (konto.UzytkownikId, z.Id);
            if (_wyslaneSms.TryGetValue(klucz, out var poziom) && poziom <= w.Poziom) continue;

            _wyslaneSms[klucz] = w.Poziom;
            var sms = new SmsWychodzacy
            {
                Id = _idSms++,
                Data = DateTime.UtcNow,
                DoUzytkownikId = konto.UzytkownikId,
                Odbiorca = konto.Telefon ?? "***",
                Tresc = Sms.TrescOstrzezenia(z, k, w, odleglosc, DateTime.Now),
                ZgloszenieId = z.Id
            };
            _sms.Add(sms);
            wyslane.Add(sms);
        }
        return wyslane;
    }

    // Kopia dla pytającego + maskowanie (jak w prawdziwym API – strony nie dostają obiektów "z bazy")
    private Zgloszenie DlaPytajacego(Zgloszenie z)
    {
        var kopia = Klon(z);
        var pytajacy = _uzytkownicy.FirstOrDefault(u => u.Id == _tozsamosc.Id);
        Prywatnosc.Zamaskuj(kopia, Kategoria(z.KategoriaId), pytajacy);
        return kopia;
    }

    private Task<WynikWyslania> Wynik(Zgloszenie z, bool dolaczono = false, bool powtorzone = false) =>
        Task.FromResult(new WynikWyslania { Zgloszenie = DlaPytajacego(z), Dolaczono = dolaczono, Powtorzone = powtorzone });

    private static T Klon<T>(T obiekt) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(obiekt, Json), Json)!;

    private static string? Pusty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private Zgloszenie Zdarzenie(int id) =>
        _zgloszenia.FirstOrDefault(x => x.Id == id) ?? throw new InvalidOperationException("Nie ma takiego zdarzenia.");

    private Uzytkownik Uzytkownik(int id) =>
        _uzytkownicy.FirstOrDefault(u => u.Id == id) ?? throw new InvalidOperationException("Nieznany użytkownik.");

    private Kategoria? Kategoria(int id) => _kategorie.FirstOrDefault(k => k.Id == id);

    private static void Aktywnosc(Uzytkownik u, DateTime teraz)
    {
        u.OstatniaAktywnosc = teraz;
        if (u.Status != StatusKonta.Zablokowane) u.Status = StatusKonta.Aktywne;
    }

    private void Audyt(Uzytkownik u, string akcja, int? zgloszenieId, string? szczegoly) =>
        _audyt.Add(new WpisAudytu { Id = _idAudytu++, Data = DateTime.UtcNow, UzytkownikId = u.Id, UzytkownikNick = u.Nick, Akcja = akcja, ZgloszenieId = zgloszenieId, Szczegoly = szczegoly });

    private void DodajKonto(int id, string telefon, bool alerty, double? lat, double? lng, double promienKm)
    {
        _kody[id] = (telefon, "");
        _konta[id] = new KontoUzytkownika
        {
            UzytkownikId = id,
            Telefon = Sms.MaskujTelefon(telefon),
            TelefonZweryfikowany = true,
            AlertySms = alerty,
            ObszarLat = lat,
            ObszarLng = lng,
            ObszarPromienKm = promienKm
        };
    }

    // ================= DANE STARTOWE =================

    private record Glos(int Kto, bool Potwierdza, double MinutTemu, Trend? Zmiana = null);

    private void Zasiej(DateTime teraz)
    {
        // Zalany DPS: 8 × 1,3 (lokalny) × 1,5 (zagrożenie obiektu – ocena moderatora) × 1,3 (pogorszenie) = 20,28 → P1
        var dps = Dodaj(2, 3, "Woda wlewa się do piwnicy DPS-u, mieszkańcy z parteru przenoszeni na piętro.", "DPS Mokotów, wejście od podwórza",
            52.1942, 21.0233, 40, Skala.Lokalna, Odpowiedz.NieWiem, 15,
            new Glos(2, true, 25), new Glos(1, true, 12, Trend.Pogorszenie), new Glos(5, true, 6, Trend.Pogorszenie));
        DodajObserwacje(dps, 10, "Na podwórku DPS-u woda po kostki, studzienki nie odbierają.", 52.1945, 21.0229, 20, 25);
        dps.OcenaWplywu = Wplyw.Zagrozony;
        Audyt(Uzytkownik(8), "Moderacja zdarzenia", dps.Id, "wpływ na obiekt: Zagrozony – DPS potwierdził ewakuację parteru");

        Dodaj(1, 4, "Pali się altana śmietnikowa, ogień przechodzi na drzewo obok.", "ul. Ząbkowska, podwórko",
            52.2565, 21.0325, 12, Skala.Punktowa, Odpowiedz.NieWiem, 30,
            new Glos(2, true, 6));

        // Kategoria wrażliwa: inni widzą tylko obszar ~200 m, bez opisu
        Dodaj(6, 5, "Starsza sąsiadka korzysta z koncentratora tlenu, od 3 godzin nie ma prądu.", "ul. Puszczyka, Ursynów",
            52.1455, 21.0505, 25, Skala.Punktowa, Odpowiedz.Tak, 20,
            new Glos(4, true, 8));

        // Blackout: 4 × 1,7 = 6,8 → P3
        Dodaj(7, 1, "Całe osiedle bez prądu, nie działają windy ani domofony.", "Kabaty, okolice ul. Wąwozowej",
            52.1310, 21.0660, 20, Skala.WiekszyObszar, Odpowiedz.Nie, 25,
            new Glos(2, true, 18), new Glos(3, true, 16), new Glos(10, true, 10));

        // Blackout z zagrożeniem szpitala: 4 × 1,7 × 1,5 = 10,2 → P2
        var szpital = Dodaj(7, 3, "Brak prądu w kwartale przy szpitalu, szpital chodzi na agregacie.", "Al. Solidarności, przy Szpitalu Praskim",
            52.2531, 21.0410, 15, Skala.WiekszyObszar, Odpowiedz.NieWiem, 20,
            new Glos(5, true, 4));
        szpital.OcenaWplywu = Wplyw.Zagrozony;
        Audyt(Uzytkownik(8), "Moderacja zdarzenia", szpital.Id, "wpływ na obiekt: Zagrozony – szpital na zasilaniu awaryjnym");

        // Drzewo: 2 → P4 (bliskość szpitala to tylko potencjalny wpływ)
        Dodaj(11, 10, "Powalone drzewo blokuje dojazd karetek do szpitala.", "ul. Cegłowska",
            52.2915, 20.9492, 30, Skala.Punktowa, Odpowiedz.Nie, 40,
            new Glos(2, true, 20));

        Dodaj(2, 10, "Zalany przejazd pod wiaduktem, stoi w wodzie samochód.", "Wisłostrada przy Moście Gdańskim",
            52.2628, 21.0035, 60, Skala.Lokalna, Odpowiedz.NieWiem, 35,
            new Glos(1, true, 40), new Glos(4, true, 35));

        // Pojedyncze krytyczne zgłoszenie z uśpionego konta: P1, ale niska pewność → "do weryfikacji"
        Dodaj(4, 7, "Silny zapach gazu na klatce schodowej.", "ul. Wolska, blok 14",
            52.2335, 20.9705, 5, Skala.Lokalna, Odpowiedz.Tak, null);

        // Fałszywka + farma kont: 5 nowych kont potwierdza w 2 minuty, dwie zaufane osoby zaprzeczają
        // → nowe konta razem najwyżej +35 pkt, status Sporne, ryzyko manipulacji wysokie
        Dodaj(1, 6, "PALI SIĘ PAŁAC KULTURY!!!", "Plac Defilad",
            52.2318, 21.0060, 8, Skala.BardzoDuza, Odpowiedz.NieWiem, null,
            new Glos(11, true, 7.5), new Glos(12, true, 7.1), new Glos(13, true, 6.8), new Glos(14, true, 6.5), new Glos(15, true, 6.2),
            new Glos(1, false, 5), new Glos(2, false, 3));

        Dodaj(8, 2, "Nie ma wody w kranach w kilku blokach, ludzie pytają o beczkowozy.", "Bemowo, ul. Powstańców Śląskich",
            52.2385, 20.9040, 45, Skala.WiekszyObszar, Odpowiedz.Nie, 30,
            new Glos(3, true, 30), new Glos(5, true, 20));

        Dodaj(5, 1, "Burza z gradem, połamane gałęzie, uważajcie na zerwane reklamy.", "Żoliborz, pl. Wilsona",
            52.2693, 20.9845, 15, Skala.WiekszyObszar, Odpowiedz.NieWiem, 20,
            new Glos(3, true, 10));

        Dodaj(9, 5, "Nie działa sieć komórkowa ani internet od godziny – padł nadajnik.", "Grochów, ul. Grochowska",
            52.2440, 21.0950, 50, Skala.Rozlegla, Odpowiedz.Nie, 25,
            new Glos(2, true, 30));

        Dodaj(7, 4, "Zerwana linia energetyczna leży na chodniku.", "Targówek, ul. Kondratowicza",
            52.2905, 21.0480, 35, Skala.Punktowa, Odpowiedz.NieWiem, 60);

        Dodaj(13, 3, "Punkt wody oligoceńskiej czynny, kolejka ok. 20 min. Weź własny baniak.", "Pole Mokotowskie",
            52.2136, 21.0016, 20, Skala.Punktowa, Odpowiedz.Nie, 15,
            new Glos(1, true, 10));

        // Nieaktualne (STALE): brak nowych informacji od kilku godzin – to NIE znaczy, że prąd wrócił
        Dodaj(7, 3, "Brak prądu na całej ulicy.", "Saska Kępa, ul. Francuska",
            52.2310, 21.0600, 520, Skala.Lokalna, Odpowiedz.Nie, 30,
            new Glos(1, true, 470));

        // ---------- Zamknięte (historia) ----------
        var zalana = Dodaj(2, 1, "Zalana jezdnia, woda do połowy kół.", "Wał Miedzeszyński",
            52.2290, 21.0560, 300, Skala.Lokalna, Odpowiedz.Nie, 30,
            new Glos(2, true, 290), new Glos(5, true, 280));
        zalana.Decyzja = StatusZgloszenia.Rozwiazane;
        zalana.ZweryfikowalId = 8;
        Audyt(Uzytkownik(8), "Moderacja zdarzenia", zalana.Id, "decyzja: Rozwiazane – woda zeszła");

        var falszywka = Dodaj(4, 10, "Wybuch na Dworcu Centralnym, ewakuacja!", "Dworzec Centralny",
            52.2289, 21.0030, 180, Skala.BardzoDuza, Odpowiedz.Tak, null,
            new Glos(1, false, 170), new Glos(3, false, 165));
        falszywka.Decyzja = StatusZgloszenia.Falszywe;
        falszywka.ZweryfikowalId = 8;
        Audyt(Uzytkownik(8), "Moderacja zdarzenia", falszywka.Id, "decyzja: Falszywe – brak potwierdzenia w terenie");

        // Startowe SMS-y (już "wysłane" przed uruchomieniem demo – bez wyskakującego okienka)
        foreach (var z in _zgloszenia)
        {
            Przelicz(z, teraz, rozsylajSms: false);
            RozeslijSms(z);
        }
    }

    // Zdarzenie testowe "sprzed X minut" razem z głosami
    private Zgloszenie Dodaj(int kategoriaId, int autorId, string opis, string adres, double lat, double lng,
        double minutTemu, Skala skala, Odpowiedz zycie, int? dokladnosc, params Glos[] glosy)
    {
        var teraz = DateTime.UtcNow;
        var autor = Uzytkownik(autorId);
        var kategoria = Kategoria(kategoriaId);
        var data = teraz.AddMinutes(-minutTemu);

        var z = new Zgloszenie
        {
            Id = _idZgloszenia++,
            IdLokalne = Guid.NewGuid(),
            AutorId = autor.Id,
            AutorNick = autor.Nick,
            WagaAutora = OcenaZgloszen.WagaGlosu(autor, data),
            AutorNoweKonto = OcenaZgloszen.CzyNoweKonto(autor, data),
            KategoriaId = kategoriaId,
            Opis = opis,
            Adres = adres,
            Lat = lat,
            Lng = lng,
            DokladnoscM = dokladnosc,
            Skala = skala,
            ZagrozenieZycia = zycie,
            DataObserwacji = data,
            DataOdebrania = data,
            DataAktualizacji = data,
            WygasaO = OcenaZgloszen.CzasWygasniecia(data, kategoria)
        };

        foreach (var g in glosy.OrderByDescending(g => g.MinutTemu))
        {
            var u = Uzytkownik(g.Kto);
            var dataGlosu = teraz.AddMinutes(-g.MinutTemu);
            z.Oceny.Add(new Ocena
            {
                Id = _idOceny++,
                ZgloszenieId = z.Id,
                IdLokalne = Guid.NewGuid(),
                UzytkownikId = u.Id,
                UzytkownikNick = u.Nick,
                CzyPotwierdza = g.Potwierdza,
                Zmiana = g.Zmiana,
                WagaGlosu = OcenaZgloszen.WagaGlosu(u, dataGlosu),
                ZNowegoKonta = OcenaZgloszen.CzyNoweKonto(u, dataGlosu),
                Data = dataGlosu
            });
            if (g.Potwierdza) z.WygasaO = OcenaZgloszen.PrzedluzWaznosc(z, kategoria, dataGlosu);
            if (dataGlosu > z.DataAktualizacji) z.DataAktualizacji = dataGlosu;
        }

        _zgloszenia.Add(z);
        return z;
    }

    private void DodajObserwacje(Zgloszenie z, int autorId, string opis, double lat, double lng, double minutTemu, int? dokladnosc)
    {
        var autor = Uzytkownik(autorId);
        var data = DateTime.UtcNow.AddMinutes(-minutTemu);
        z.Obserwacje.Add(new Obserwacja
        {
            Id = _idObserwacji++,
            ZgloszenieId = z.Id,
            IdLokalne = Guid.NewGuid(),
            AutorId = autor.Id,
            AutorNick = autor.Nick,
            WagaAutora = OcenaZgloszen.WagaGlosu(autor, data),
            ZNowegoKonta = OcenaZgloszen.CzyNoweKonto(autor, data),
            Opis = opis,
            Lat = lat,
            Lng = lng,
            DokladnoscM = dokladnosc,
            Skala = z.Skala,
            DataObserwacji = data,
            DataOdebrania = data
        });
        z.WygasaO = OcenaZgloszen.PrzedluzWaznosc(z, Kategoria(z.KategoriaId), data);
        if (data > z.DataAktualizacji) z.DataAktualizacji = data;
    }
}
