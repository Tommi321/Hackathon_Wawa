namespace Hackathon_Wawa.Api.Models;

public class StoredReportImage
{
    public int Id { get; set; }
    public int ReportId { get; set; }
    public Guid OperationId { get; set; }
    public string Url { get; set; } = "";
    public long Size { get; set; }
    public DateTime AddedAt { get; set; }
    public string ModerationStatus { get; set; } = "Oczekuje";
}
