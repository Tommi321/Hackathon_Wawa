using System.ComponentModel.DataAnnotations;

namespace Hackathon_Wawa.Shared.Dtos;

public record ReportDto
{
    public required Guid Id { get; init; }

    [Range(1, int.MaxValue)]
    public required int CategoryId { get; init; }

    [Required, StringLength(50)]
    public required string CategoryName { get; init; }

    [Required, StringLength(50)]
    public required string IconKey { get; init; }

    [Range(-90, 90)]
    public required double Latitude { get; init; }

    [Range(-180, 180)]
    public required double Longitude { get; init; }

    [StringLength(500)]
    public string? Description { get; init; }

    [Url]
    public string? PhotoUrl { get; init; }

    public required DateTime CreatedAt { get; init; }
    public required DateTime ExpiresAt { get; init; }

    [Range(0, int.MaxValue)]
    public required int ConfirmationsCount { get; init; }

    [Range(0, int.MaxValue)]
    public required int DenialsCount { get; init; }
}