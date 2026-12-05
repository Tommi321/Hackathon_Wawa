namespace Hackathon_Wawa.Api.Models;

public class Report
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public User User { get; set; } = null!;

    public long? IncidentId { get; set; }
    public Incident? Incident { get; set; }

    public string Category { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? MediaUrl { get; set; }

    public double Latitude { get; set; }
    public double Longitude { get; set; }

    public Guid ClientOperationId { get; set; } = Guid.NewGuid();
    public string SyncStatus { get; set; } = "CONFIRMED"; // LOCAL_SAVED, PENDING, CONFIRMED, REJECTED

    public DateTimeOffset ObservedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<ReportVote> Votes { get; set; } = new();
}