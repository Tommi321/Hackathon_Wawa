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
    public string? PhotoUrl { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public int ConfirmationsCount { get; set; }
    public int DenialsCount { get; set; }
}
