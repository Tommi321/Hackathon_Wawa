using System.ComponentModel.DataAnnotations;
using System;

namespace Hackathon_Wawa.Shared.Dtos;

public record LoginRequest
{
    [Required(ErrorMessage = "Email jest wymagany.")]
    [EmailAddress(ErrorMessage = "Niepoprawny format adresu email.")]
    public required string Email { get; init; }

    [Required(ErrorMessage = "Hasło jest wymagane.")]
    public required string Password { get; init; }
}