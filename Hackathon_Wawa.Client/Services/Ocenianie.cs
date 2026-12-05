using Tarcza.Wspolne.Logika;
using Tarcza.Wspolne.Modele;

namespace Tarcza.Services;

// Zdarzenie + kategoria + ocena (pewność, priorytet, ryzyko) – gotowe do wyświetlenia
public record ZgloszenieWidok(Zgloszenie Z, Kategoria Kategoria, WynikOceny Ocena)
{
    public bool Otwarte => OcenaZgloszen.CzyOtwarte(Z.Status);

    public bool PunktPomocy => Kategoria.PunktPomocy;
}

// Pobiera zdarzenia i dokleja do nich kategorię i ocenę.
// Ocenę liczy SERWER (Zgloszenie.Wynik) – klient nie ustala globalnych ocen (rozdz. 7 specyfikacji).
// Gdy serwer jej nie przysłał (np. stary zapis offline), liczymy szacunek i oznaczamy go jako tymczasowy.
// Bez sieci zwracamy ostatni znany stan – strony pokazują jego datę (DaneZ).
public class Ocenianie(IDaneService dane, KolejkaOfflineService kolejka, SesjaService sesja)
{
    private List<Kategoria>? _kategorie;
    private List<ObiektKrytyczny>? _obiekty;

    // Ostatnio pobrana lista – z niej działają alerty zbliżeniowe także bez internetu
    public List<ZgloszenieWidok>? Ostatnie { get; private set; }

    // Kiedy dane były aktualne (czas ostatniej udanej synchronizacji)
    public DateTime? DaneZ { get; private set; }

    public event Action? Odswiezono;

    public async Task<List<Kategoria>> KategorieAsync() =>
        _kategorie is { Count: > 0 } ? _kategorie : _kategorie = await dane.PobierzKategorieAsync();

    public async Task<List<ObiektKrytyczny>> ObiektyAsync() =>
        _obiekty is { Count: > 0 } ? _obiekty : _obiekty = await dane.PobierzObiektyAsync();

    public async Task<List<ZgloszenieWidok>> PobierzWszystkieAsync()
    {
        await sesja.InicjalizujAsync();
        await kolejka.InicjalizujAsync();

        // Bez sieci (także symulowany brak) nie pytamy serwera – pokazujemy ostatni znany stan
        if (!kolejka.Online && Ostatnie is not null) return Ostatnie;

        var kategorie = await KategorieAsync();
        var obiekty = await ObiektyAsync();
        var zgloszenia = await dane.PobierzZgloszeniaAsync();
        var teraz = DateTime.UtcNow;
        Ostatnie = zgloszenia.Select(z => Widok(z, kategorie, obiekty, teraz)).ToList();
        DaneZ = dane.DaneZ;
        Odswiezono?.Invoke();
        return Ostatnie;
    }

    public async Task<ZgloszenieWidok?> PobierzAsync(int id)
    {
        await sesja.InicjalizujAsync();
        await kolejka.InicjalizujAsync();
        if (!kolejka.Online) return Ostatnie?.FirstOrDefault(w => w.Z.Id == id) ?? await ZPamieciAsync(id);

        var z = await dane.PobierzZgloszenieAsync(id);
        return z is null ? null : await WidokAsync(z);
    }

    private async Task<ZgloszenieWidok?> ZPamieciAsync(int id)
    {
        var z = await dane.PobierzZgloszenieAsync(id);   // tryb Api: z zapisanej kopii
        return z is null ? null : await WidokAsync(z);
    }

    public async Task<ZgloszenieWidok> WidokAsync(Zgloszenie z)
    {
        var w = Widok(z, await KategorieAsync(), await ObiektyAsync(), DateTime.UtcNow);
        if (Ostatnie is not null)
        {
            int i = Ostatnie.FindIndex(x => x.Z.Id == z.Id);
            if (i >= 0) Ostatnie[i] = w;
        }
        return w;
    }

    private static ZgloszenieWidok Widok(Zgloszenie z, List<Kategoria> kategorie, List<ObiektKrytyczny> obiekty, DateTime teraz)
    {
        var kategoria = kategorie.FirstOrDefault(k => k.Id == z.KategoriaId)
            ?? new Kategoria { Id = z.KategoriaId, Nazwa = "Nieznana kategoria" };

        var wynik = z.Wynik;
        if (wynik is null)
        {
            wynik = OcenaZgloszen.Ocen(z, kategoria, obiekty, teraz);
            wynik.Tymczasowa = true;
        }
        return new ZgloszenieWidok(z, kategoria, wynik);
    }
}
