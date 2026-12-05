using System.ComponentModel.DataAnnotations;

namespace Hackathon_Wawa.Shared.Dtos;

public record AuthResponse
{
    [Required]
    public required string Token { get; init; }

    [Required, StringLength(30)]
    public required string Username { get; init; }

    public required bool IsVerified { get; init; }
}

