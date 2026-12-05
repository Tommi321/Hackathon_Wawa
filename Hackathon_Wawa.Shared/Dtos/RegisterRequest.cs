using System.ComponentModel.DataAnnotations;

namespace Hackathon_Wawa.Shared.Dtos;

public record RegisterRequest
{
    [Required(ErrorMessage = "Nazwa użytkownika jest wymagana.")]
    [StringLength(30, MinimumLength = 3, ErrorMessage = "Nazwa musi mieć od 3 do 30 znaków.")]
    public string Username { get; init; } = string.Empty;

    [Required(ErrorMessage = "Email jest wymagany.")]
    [EmailAddress(ErrorMessage = "Niepoprawny format adresu email.")]
    public string Email { get; init; } = string.Empty;

    [Required(ErrorMessage = "Hasło jest wymagane.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Hasło musi mieć od 8 do 100 znaków.")]
    public string Password { get; init; } = string.Empty;
}