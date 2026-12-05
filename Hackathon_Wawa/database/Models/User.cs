namespace Hackathon_Wawa.Api.Models;

public class User
{
    public long Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? PasswordHash { get; set; }
    public string Role { get; set; } = "mieszkaniec"; // mieszkaniec / sztab
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<Report> Reports { get; set; } = new();
    public List<ReportVote> Votes { get; set; } = new();
}