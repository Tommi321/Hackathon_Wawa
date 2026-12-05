namespace Hackathon_Wawa.Api.Models;

public class ReportVote
{
    public long Id { get; set; }
    public long ReportId { get; set; }
    public Report Report { get; set; } = null!;

    public long UserId { get; set; }
    public User User { get; set; } = null!;

    public string VoteType { get; set; } = "confirm"; // confirm, dispute, abuse
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}