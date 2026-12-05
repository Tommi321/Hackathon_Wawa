namespace Hackathon_Wawa.Shared.Dtos;

public record CategoryDto
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string IconKey { get; init; } = string.Empty;
    public int DefaultTtlMinutes { get; init; }
}