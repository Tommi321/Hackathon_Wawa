namespace Hackathon_Wawa.Shared.Dtos;

public record ReportDto
{
    public Guid Id { get; init; }
    public int CategoryId { get; init; }
    public string CategoryName { get; init; } = string.Empty;
    public string IconKey { get; init; } = string.Empty;
    public double Latitude { get; init; }
    public double Longitude { get; init; }
    public string Description { get; init; } = string.Empty;
    public string? PhotoUrl { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime ExpiresAt { get; init; }
    public int ConfirmationsCount { get; init; }
    public int DenialsCount { get; init; }
}