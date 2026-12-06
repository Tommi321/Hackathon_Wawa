namespace Hackathon_Wawa.Api.Models;

public class StoredReport
{
    public int Id { get; set; }
    public Guid PublicId { get; set; }
    public int? AuthorId { get; set; }
    public int CategoryId { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string Description { get; set; } = "";
    public string? Adres { get; set; }
    public int? DokladnoscM { get; set; }
    public string? ZagrozenieZycia { get; set; }
    public DateTime? ObservedAt { get; set; }
    public string? PhotoUrl { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public int ConfirmationsCount { get; set; }
    public int DenialsCount { get; set; }
    public string? ModerationStatus { get; set; }
    public string? AssessmentScale { get; set; }
    public string? AssessmentImpact { get; set; }
    public string? AssessmentTrend { get; set; }

    public string StatusAt(DateTime now) => ModerationStatus is "RESOLVED" or "FALSE_REPORT" ? ModerationStatus :
        ExpiresAt <= now ? "STALE" :
        ModerationStatus ?? (ConfirmationsCount >= 3 && ConfirmationsCount > DenialsCount ? "CORROBORATED" :
            DenialsCount >= 2 && DenialsCount >= ConfirmationsCount ? "DISPUTED" : "UNVERIFIED");
}
