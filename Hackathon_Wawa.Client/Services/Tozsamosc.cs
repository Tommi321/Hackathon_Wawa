using Tarcza.Wspolne.Modele;

namespace Tarcza.Services;

// Kto korzysta z aplikacji – potrzebne serwisowi danych (nagłówek dla API, maskowanie w trybie demo).
// Ustawia ją SesjaService. Po dodaniu prawdziwego logowania tu trafi token JWT.
public class Tozsamosc
{
    public Uzytkownik? Uzytkownik { get; set; }

    public int? Id => Uzytkownik?.Id;

    public string? Token { get; set; }
}
