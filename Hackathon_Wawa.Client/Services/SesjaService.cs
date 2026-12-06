using Tarcza.Wspolne.Logika;
using Tarcza.Wspolne.Modele;

namespace Tarcza.Services;

// Kto jest "zalogowany". Na razie to przełącznik do demo (wybór z listy w menu).
// Prawdziwe logowanie to numer telefonu + kod SMS → token JWT od backendu.
// Wtedy wystarczy podmienić tę klasę, a strony dalej używają Sesja.Aktualny.
public class SesjaService(IDaneService dane, PamiecLokalna pamiec, Tozsamosc tozsamosc)
{
    private const string Klucz = "tarcza-uzytkownik";
    private Task? _inicjalizacja;

    public Uzytkownik? Aktualny { get; private set; }

    public List<Uzytkownik> Wszyscy { get; private set; } = new();

    // Moderator weryfikuje treści – to nie jest sztab kryzysowy (specyfikacja v2.0)
    public bool CzyModerator => Aktualny?.Rola is Rola.Moderator or Rola.Admin;

    // Zgłaszać i oceniać mogą tylko osoby z potwierdzoną tożsamością (ta sama reguła co na serwerze)
    public bool MozeZglaszac => OcenaZgloszen.MozeZglaszac(Aktualny);

    public event Action? Zmiana;

    // Bezpieczne do wołania wiele razy – wczytuje tylko raz
    public Task InicjalizujAsync() => _inicjalizacja ??= WczytajAsync();

    private async Task WczytajAsync()
    {
        var id = await pamiec.WczytajAsync<int?>(Klucz) ?? 1;
        try
        {
            await UstawAsync(id);
        }
        catch (HttpRequestException) when (dane is ApiDaneService)
        {
            // The public map can still start while the API is unavailable.
        }
    }

    public async Task ZalogujJakoAsync(int id)
    {
        await UstawAsync(id);
        await pamiec.ZapiszAsync(Klucz, id);
    }

    // Np. po decyzji moderatora, gdy zmieniły się punkty
    public Task OdswiezAsync() => UstawAsync(Aktualny?.Id ?? 1);

    private async Task UstawAsync(int id)
    {
        Wszyscy = await dane.PobierzUzytkownikowAsync();
        Aktualny = Wszyscy.FirstOrDefault(u => u.Id == id) ?? Wszyscy.FirstOrDefault();
        tozsamosc.Uzytkownik = Aktualny;
        Zmiana?.Invoke();
    }
}
