namespace Hackathon_Wawa.Shared.Dtos;

public record CategoryDto
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string IconKey { get; init; } = string.Empty;
    public int DefaultTtlMinutes { get; init; }

    // Jak zagrożenie rozchodzi się w terenie ("Bezpieczny korytarz"):
    // Brak, Statyczne, Zalanie, Pozar, Chemiczne – od tego zależy kształt strefy rażenia
    public string HazardKind { get; init; } = "Brak";

    // Promień strefy, gdy zgłaszający nie zna zasięgu zdarzenia
    public int DefaultRadiusM { get; init; } = 150;
}