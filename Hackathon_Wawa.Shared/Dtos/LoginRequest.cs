using System.ComponentModel.DataAnnotations;

namespace Hackathon_Wawa.Shared.Dtos;

public record LoginRequest
{
    [Required(ErrorMessage = "Email jest wymagany.")]
    [EmailAddress(ErrorMessage = "Niepoprawny format adresu email.")]
    public string Email { get; init; } = string.Empty;

    [Required(ErrorMessage = "Hasło jest wymagane.")]
    public string Password { get; init; } = string.Empty;
}