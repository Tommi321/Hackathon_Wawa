using System.Text.Json;
using Microsoft.JSInterop;

namespace Tarcza.Services;

// Zapis w pamięci przeglądarki (localStorage). Zostaje po zamknięciu karty
// i działa bez internetu – stąd kolejka offline i ostatnie znane dane.
public class PamiecLokalna(IJSRuntime js)
{
    private static readonly JsonSerializerOptions Opcje = new(JsonSerializerDefaults.Web);

    public async Task ZapiszAsync<T>(string klucz, T wartosc, bool wymagany = false)
    {
        try
        {
            await js.InvokeVoidAsync("tarcza.zapisz", klucz, JsonSerializer.Serialize(wartosc, Opcje));
        }
        catch (JSException) when (!wymagany)
        {
            // Pamięć pełna albo tryb prywatny – trudno, działamy dalej bez zapisu
        }
    }

    public async Task<T?> WczytajAsync<T>(string klucz)
    {
        try
        {
            var json = await js.InvokeAsync<string?>("tarcza.wczytaj", klucz);
            return string.IsNullOrEmpty(json) ? default : JsonSerializer.Deserialize<T>(json, Opcje);
        }
        catch (Exception ex) when (ex is JSException or JsonException)
        {
            return default;
        }
    }
}
