namespace Tarcza.Services;

// Wyskakujące powiadomienia ("Zgłoszenie wysłane").
// Dowolna strona woła:  Komunikaty.Pokaz("Tekst");
// a komponent <Powiadomienia /> w MainLayout je wyświetla.
public class PowiadomieniaService
{
    public event Action<Powiadomienie>? NowePowiadomienie;

    // typ: "sukces", "info" albo "blad"
    public void Pokaz(string tekst, string typ = "sukces")
    {
        NowePowiadomienie?.Invoke(new Powiadomienie(tekst, typ));
    }
}

public record Powiadomienie(string Tekst, string Typ)
{
    public Guid Id { get; } = Guid.NewGuid();
}
