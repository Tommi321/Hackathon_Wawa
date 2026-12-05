namespace Hackathon_Wawa.Shared.Dtos;

public record CreateReportRequest
{
    public int CategoryId { get; init; }
    public double Latitude { get; init; }
    public double Longitude { get; init; }
    public string Description { get; init; } = string.Empty;
    public string? PhotoUrl { get; init; }
}