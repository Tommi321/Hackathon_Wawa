using System.ComponentModel.DataAnnotations;
using System;

namespace Hackathon_Wawa.Shared.Dtos;

public record RegisterRequest
{
    [Required(ErrorMessage = "Nazwa użytkownika jest wymagana.")]
    [StringLength(30, MinimumLength = 3, ErrorMessage = "Nazwa musi mieć od 3 do 30 znaków.")]
    public required string Username { get; init; }

    [Required(ErrorMessage = "Email jest wymagany.")]
    [EmailAddress(ErrorMessage = "Niepoprawny format adresu email.")]
    public required string Email { get; init; }

    [Required(ErrorMessage = "Hasło jest wymagane.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Hasło musi mieć co najmniej 8 znaków.")]
    public required string Password { get; init; }
}