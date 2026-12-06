namespace Hackathon_Wawa.Api.Models;

public class ClientVote
{
    public int Id { get; set; }
    public int ReportId { get; set; }
    public int UserId { get; set; }
    public Guid OperationId { get; set; }
    public bool IsConfirmed { get; set; }
    public DateTime VotedAt { get; set; }
}
