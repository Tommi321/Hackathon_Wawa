using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using Tarcza.Wspolne.Modele;

namespace Tarcza.Services;

// Zdjęcie albo film zapisany w pamięci telefonu (IndexedDB), zanim trafi na serwer.
// Klucz wskazuje plik w IndexedDB, Miniatura to mały podgląd (data URL).
public record PlikLokalny(string Klucz, TypMediow Typ, long RozmiarB, double? CzasTrwaniaS, string Miniatura, string Nazwa);

// Obsługa plików robi JavaScript (wwwroot/js/tarcza.js → tarcza.media):
//  - zdjęcie: zmniejsza do 1600 px i zapisuje jako JPEG – to usuwa też metadane (w tym GPS z aparatu),
//  - film: sprawdza długość (≤ 30 s) i rozmiar (≤ 25 MB), robi miniaturę z klatki,
//  - zapisuje plik w IndexedDB, bo localStorage jest za mały i nie trzyma plików.
public class MediaLokalne(IJSRuntime js)
{
    public const int MaksPlikow = 3;

    public async Task<(PlikLokalny? Plik, string? Blad)> PrzygotujAsync(ElementReference input)
    {
        try
        {
            var w = await js.InvokeAsync<Odpowiedz>("tarcza.media.przygotuj", input);
            if (w.Blad is not null) return (null, w.Blad);
            return (new PlikLokalny(w.Klucz!, w.Typ, w.RozmiarB, w.CzasTrwaniaS, w.Miniatura ?? "", w.Nazwa ?? ""), null);
        }
        catch (JSException)
        {
            return (null, "Nie udało się odczytać pliku.");
        }
    }

    public async Task UsunAsync(string klucz)
    {
        try { await js.InvokeVoidAsync("tarcza.media.usun", klucz); }
        catch (JSException) { }
    }

    private class Odpowiedz
    {
        public string? Blad { get; set; }
        public string? Klucz { get; set; }
        public TypMediow Typ { get; set; }
        public long RozmiarB { get; set; }
        public double? CzasTrwaniaS { get; set; }
        public string? Miniatura { get; set; }
        public string? Nazwa { get; set; }
    }
}
