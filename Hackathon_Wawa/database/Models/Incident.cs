namespace Hackathon_Wawa.Api.Models;

public class Incident
{
    public long Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string? Summary { get; set; }

    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public int RadiusMeters { get; set; } = 100;

    public string Priority { get; set; } = "P4"; // P1 - P4
    public string Status { get; set; } = "UNVERIFIED";
    public int ConfidenceScore { get; set; } = 0;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<Report> Reports { get; set; } = new();
}