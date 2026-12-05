using System.ComponentModel.DataAnnotations;

namespace Hackathon_Wawa.Shared.Dtos;

public record MediaUploadResponse
{
    [Required, Url]
    public required string PhotoUrl { get; init; }
}