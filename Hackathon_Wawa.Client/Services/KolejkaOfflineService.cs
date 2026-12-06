using Microsoft.JSInterop;
using Tarcza.Wspolne.Modele;

namespace Tarcza.Services;

public enum TypOperacji { Zgloszenie, Glos, Media, Naduzycie }

// Statusy ze specyfikacji: lokalne, oczekuje, wysłane, przyjęte, odrzucone.
// Nie sugerujemy dostarczenia bez ACK: "Wyslana" znaczy "czekamy na potwierdzenie serwera".
public enum StatusOperacji { Lokalna, Oczekuje, Wyslana, Przyjeta, Odrzucona }

// T0 krytyczne (zagrożenie życia), T1 nowe zagrożenia, T2 głosy i aktualizacje, T3 multimedia
public enum PriorytetOperacji { T0, T1, T2, T3 }

// Jedna operacja w kolejce (Outbox ze specyfikacji): ID, typ, źródło, payload, czas, priorytet,
// status, próby, zależności.
public class Operacja
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public TypOperacji Typ { get; set; }
    public PriorytetOperacji Priorytet { get; set; }
    public StatusOperacji Status { get; set; } = StatusOperacji.Lokalna;
    public int UzytkownikId { get; set; }                 // źródło
    public DateTime Utworzono { get; set; } = DateTime.UtcNow;
    public int Proby { get; set; }
    public DateTime? NastepnaProba { get; set; }
    public Guid? ZaleznaOd { get; set; }                   // np. zdjęcie czeka, aż serwer przyjmie zgłoszenie
    public string Opis { get; set; } = "";                 // do listy "Moje zgłoszenia"
    public string? Blad { get; set; }
    public bool WyslanoSms { get; set; }                   // użytkownik wysłał też SMS-a (to jeszcze nie ACK!)

    // Payload (jedno z poniższych, zależnie od typu)
    public NoweZgloszenie? Zgloszenie { get; set; }
    public NowaOcena? Glos { get; set; }
    public NoweNaduzycie? Naduzycie { get; set; }
    public PlikLokalny? Plik { get; set; }
    public int? ZgloszenieId { get; set; }                 // dla głosu, nadużycia i zdjęcia (po ACK zgłoszenia)

    // Wynik po ACK
    public int? IdSerwera { get; set; }
    public bool Dolaczono { get; set; }
    public DateTime? Przyjeto { get; set; }
}

// OFFLINE-FIRST: najpierw trwały zapis w telefonie, potem synchronizacja (rozdz. 4 specyfikacji).
// 1. Każda akcja (zgłoszenie, głos, zdjęcie, nadużycie) trafia najpierw do kolejki w localStorage.
// 2. Jest sieć → wysyłamy po kolei według priorytetu (T0 → T3), zdjęcia po tekście.
// 3. Brak odpowiedzi → ponowienie z rosnącym odstępem (backoff), co 15 s i po powrocie do aplikacji.
// 4. Operację usuwamy dopiero po ACK serwera; ponowna wysyłka nie robi duplikatu (IdLokalne).
// Do demo jest przełącznik "Symuluj brak sieci".
public class KolejkaOfflineService(IJSRuntime js, IDaneService dane, PamiecLokalna pamiec, PowiadomieniaService komunikaty, Tozsamosc tozsamosc) : IDisposable
{
    private string Klucz => dane is ApiDaneService ? "tarcza-kolejka-api" : "tarcza-kolejka-v2";
    private DotNetObjectReference<KolejkaOfflineService>? _uchwyt;
    private Task? _inicjalizacja;
    private bool _przegladarkaOnline = true;
    private bool _przetwarzanie;
    private Timer? _zegar;

    public bool SymulacjaOffline { get; private set; }

    public bool Online => _przegladarkaOnline && !SymulacjaOffline;

    public List<Operacja> Operacje { get; private set; } = new();

    // Nie przyjęte i nie odrzucone
    public List<Operacja> Oczekujace => Operacje.Where(o => o.Status is StatusOperacji.Lokalna or StatusOperacji.Oczekuje or StatusOperacji.Wyslana).ToList();

    public List<Operacja> OczekujaceZgloszenia => Oczekujace.Where(o => o.Typ == TypOperacji.Zgloszenie).ToList();

    // Strony nasłuchują, żeby odświeżyć wskaźnik połączenia, listę i mapę
    public event Action? Zmiana;

    // Serwer przyjął operację – mapa może pobrać świeże dane
    public event Action<Operacja>? Przyjeto;

    public Task InicjalizujAsync() => _inicjalizacja ??= WczytajAsync();

    private async Task WczytajAsync()
    {
        Operacje = await pamiec.WczytajAsync<List<Operacja>>(Klucz) ?? new();

        // Aplikacja zamknęła się w trakcie wysyłki → nie wiemy, czy serwer przyjął: wysyłamy jeszcze raz (idempotencja)
        foreach (var o in Operacje.Where(o => o.Status == StatusOperacji.Wyslana)) o.Status = StatusOperacji.Oczekuje;
        // Przyjęte starsze niż doba sprzątamy
        var zalezne = Oczekujace.Select(o => o.ZaleznaOd).ToHashSet();
        Operacje.RemoveAll(o => o.Status == StatusOperacji.Przyjeta && o.Przyjeto < DateTime.UtcNow.AddDays(-1)
            && !zalezne.Contains(o.Id));
        await ZapiszAsync();

        _uchwyt = DotNetObjectReference.Create(this);
        try
        {
            _przegladarkaOnline = await js.InvokeAsync<bool>("tarcza.sledzPolaczenie", _uchwyt);
        }
        catch (JSException)
        {
            _przegladarkaOnline = true;
        }

        _zegar = new Timer(_ => _ = PrzetworzAsync(), null, TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(15));
        Zmiana?.Invoke();
        await PrzetworzAsync();
    }

    // ---------- Wywołania z JavaScriptu ----------

    [JSInvokable]
    public async Task UstawPolaczenie(bool online)
    {
        _przegladarkaOnline = online;
        Zmiana?.Invoke();
        await PrzetworzAsync(teraz: true);
    }

    // Powrót do aplikacji (np. odblokowanie telefonu) – dobry moment na wysyłkę
    [JSInvokable]
    public Task Widocznosc(bool widoczna) => widoczna ? PrzetworzAsync(teraz: true) : Task.CompletedTask;

    public async Task PrzelaczSymulacjeAsync()
    {
        SymulacjaOffline = !SymulacjaOffline;
        Zmiana?.Invoke();
        await PrzetworzAsync(teraz: true);
    }

    // ---------- Dodawanie operacji ----------

    // Zgłoszenie + zdjęcia. Zwraca operację zgłoszenia – po powrocie widać, czy serwer już ją przyjął.
    public async Task<Operacja> ZapiszZgloszenieAsync(NoweZgloszenie z, IEnumerable<PlikLokalny> pliki, string opis)
    {
        var op = new Operacja
        {
            Typ = TypOperacji.Zgloszenie,
            Priorytet = z.ZagrozenieZycia == Odpowiedz.Tak ? PriorytetOperacji.T0 : PriorytetOperacji.T1,
            UzytkownikId = z.AutorId,
            Zgloszenie = z,
            Opis = opis
        };
        Operacje.Add(op);
        foreach (var p in pliki)
        {
            Operacje.Add(new Operacja
            {
                Typ = TypOperacji.Media,
                Priorytet = PriorytetOperacji.T3,
                UzytkownikId = z.AutorId,
                Plik = p,
                ZaleznaOd = op.Id,
                Opis = $"{(p.Typ == TypMediow.Film ? "Film" : "Zdjęcie")} do: {opis}"
            });
        }
        try
        {
            await pamiec.ZapiszAsync(Klucz, Operacje, wymagany: true);
        }
        catch (JSException)
        {
            Operacje.RemoveAll(o => o.Id == op.Id || o.ZaleznaOd == op.Id);
            throw;
        }

        Zmiana?.Invoke();
        await PrzetworzAsync(teraz: true);
        return op;
    }

    public async Task<Operacja> ZapiszGlosAsync(int zgloszenieId, NowaOcena glos, string opis)
    {
        // Jeden aktywny głos: niewysłany wcześniejszy głos na to samo zdarzenie zastępujemy
        Operacje.RemoveAll(o => o.Typ == TypOperacji.Glos && o.ZgloszenieId == zgloszenieId && o.UzytkownikId == glos.UzytkownikId
                                && o.Status is StatusOperacji.Lokalna or StatusOperacji.Oczekuje);
        var op = new Operacja
        {
            Typ = TypOperacji.Glos,
            Priorytet = PriorytetOperacji.T2,
            UzytkownikId = glos.UzytkownikId,
            Glos = glos,
            ZgloszenieId = zgloszenieId,
            Opis = opis
        };
        Operacje.Add(op);
        await ZapiszAsync();
        Zmiana?.Invoke();
        await PrzetworzAsync(teraz: true);
        return op;
    }

    public async Task<Operacja> ZapiszNaduzycieAsync(int zgloszenieId, NoweNaduzycie n, string opis)
    {
        var op = new Operacja
        {
            Typ = TypOperacji.Naduzycie,
            Priorytet = PriorytetOperacji.T2,
            UzytkownikId = n.UzytkownikId,
            Naduzycie = n,
            ZgloszenieId = zgloszenieId,
            Opis = opis
        };
        Operacje.Add(op);
        await ZapiszAsync();
        Zmiana?.Invoke();
        await PrzetworzAsync(teraz: true);
        return op;
    }

    public Operacja? Znajdz(Guid id) => Operacje.FirstOrDefault(o => o.Id == id);

    // Głos tej osoby, który jeszcze nie dotarł na serwer
    public Operacja? OczekujacyGlos(int zgloszenieId, int uzytkownikId) =>
        Oczekujace.LastOrDefault(o => o.Typ == TypOperacji.Glos && o.ZgloszenieId == zgloszenieId && o.UzytkownikId == uzytkownikId);

    public async Task OznaczSmsAsync(Guid id)
    {
        if (Znajdz(id) is { } op)
        {
            op.WyslanoSms = true;
            await ZapiszAsync();
            Zmiana?.Invoke();
        }
    }

    public async Task UsunAsync(Guid id)
    {
        var doUsuniecia = Operacje.Where(o => o.Id == id || o.ZaleznaOd == id).ToList();
        foreach (var o in doUsuniecia)
        {
            if (o.Plik is not null) await UsunPlikAsync(o.Plik.Klucz);
            Operacje.Remove(o);
        }
        await ZapiszAsync();
        Zmiana?.Invoke();
    }

    public Task WyslijTerazAsync() => PrzetworzAsync(teraz: true);

    // ---------- Wysyłka ----------

    public async Task PrzetworzAsync(bool teraz = false)
    {
        if (_przetwarzanie || !Online) return;
        _przetwarzanie = true;
        int przyjete = 0;
        try
        {
            while (true)
            {
                var op = Operacje
                    .Where(o => o.Status is StatusOperacji.Lokalna or StatusOperacji.Oczekuje)
                    .Where(o => teraz || o.NastepnaProba is null || o.NastepnaProba <= DateTime.UtcNow)
                    .Where(o => dane is not ApiDaneService ||
                        (tozsamosc.Uzytkownik is null && o.UzytkownikId == 0 && o.Typ is (TypOperacji.Zgloszenie or TypOperacji.Media)) ||
                        (tozsamosc.Uzytkownik is { } u && u.Id == o.UzytkownikId &&
                            (o.Typ != TypOperacji.Glos || u.TozsamoscPotwierdzona)))
                    .Where(GotowaZaleznosc)
                    .OrderBy(o => o.Priorytet)
                    .ThenBy(o => o.Utworzono)
                    .FirstOrDefault();
                if (op is null || !Online) break;

                op.Status = StatusOperacji.Wyslana;
                op.Proby++;
                await ZapiszAsync();
                Zmiana?.Invoke();

                try
                {
                    await WyslijAsync(op);
                    op.Status = StatusOperacji.Przyjeta;
                    op.Przyjeto = DateTime.UtcNow;
                    op.Blad = null;
                    // Liczymy tylko te, które czekały (nowe zgłoszenie ma własny komunikat na stronie)
                    if (DateTime.UtcNow - op.Utworzono > TimeSpan.FromSeconds(5)) przyjete++;
                    if (op.Plik is not null) await UsunPlikAsync(op.Plik.Klucz);
                    await ZapiszAsync();
                    Przyjeto?.Invoke(op);
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
                {
                    // Sieć niby jest, ale serwer nie odpowiada – spróbujemy później (backoff do 5 min)
                    op.Status = StatusOperacji.Oczekuje;
                    op.NastepnaProba = DateTime.UtcNow.AddSeconds(Math.Min(300, 5 * Math.Pow(2, op.Proby - 1)));
                    op.Blad = "Serwer nie odpowiada – ponowimy automatycznie.";
                    await ZapiszAsync();
                    break;
                }
                catch (ApiDaneService.SesjaWygaslaException ex)
                {
                    op.Status = StatusOperacji.Oczekuje;
                    op.NastepnaProba = DateTime.UtcNow.AddMinutes(5);
                    op.Blad = ex.Message;
                    await ZapiszAsync();
                    break;
                }
                catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException)
                {
                    // Serwer odpowiedział "nie" (np. zdarzenie zamknięte) – nie ponawiamy
                    op.Status = StatusOperacji.Odrzucona;
                    op.Blad = ex.Message;
                    await ZapiszAsync();
                }
            }
        }
        finally
        {
            _przetwarzanie = false;
        }

        if (przyjete > 0)
        {
            komunikaty.Pokaz(przyjete == 1 ? "Wysłano zapisaną operację – serwer potwierdził odbiór" : $"Serwer potwierdził odbiór zapisanych operacji: {przyjete}");
        }
        Zmiana?.Invoke();
    }

    // Zdjęcie wysyłamy dopiero po ACK zgłoszenia (znamy wtedy jego numer na serwerze)
    private bool GotowaZaleznosc(Operacja o)
    {
        if (o.ZaleznaOd is null) return true;
        var rodzic = Znajdz(o.ZaleznaOd.Value);
        if (rodzic is null) return false;
        if (rodzic.Status == StatusOperacji.Odrzucona)
        {
            o.Status = StatusOperacji.Odrzucona;
            o.Blad = "Zgłoszenie zostało odrzucone.";
            return false;
        }
        return rodzic.Status == StatusOperacji.Przyjeta;
    }

    private async Task WyslijAsync(Operacja op)
    {
        switch (op.Typ)
        {
            case TypOperacji.Zgloszenie:
                var wynik = await dane.DodajZgloszenieAsync(op.Zgloszenie!);
                op.IdSerwera = wynik.Zgloszenie.Id;
                op.Dolaczono = wynik.Dolaczono;
                break;
            case TypOperacji.Glos:
                await dane.OcenAsync(op.ZgloszenieId!.Value, op.Glos!);
                op.IdSerwera = op.ZgloszenieId;
                break;
            case TypOperacji.Naduzycie:
                await dane.ZglosNaduzycieAsync(op.ZgloszenieId!.Value, op.Naduzycie!);
                op.IdSerwera = op.ZgloszenieId;
                break;
            case TypOperacji.Media:
                var rodzic = Znajdz(op.ZaleznaOd!.Value)!;
                var media = await dane.DodajMediaAsync(rodzic.IdSerwera!.Value, op.Id, op.Plik!);
                op.IdSerwera = media.ZgloszenieId;
                break;
        }
    }

    private Task ZapiszAsync() => pamiec.ZapiszAsync(Klucz, Operacje);

    private async Task UsunPlikAsync(string klucz)
    {
        try { await js.InvokeVoidAsync("tarcza.media.usun", klucz); }
        catch (JSException) { }
    }

    public void Dispose()
    {
        _zegar?.Dispose();
        _uchwyt?.Dispose();
    }
}
