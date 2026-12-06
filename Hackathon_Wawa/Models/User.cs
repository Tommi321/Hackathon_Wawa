using System;

namespace Hackathon_Wawa.Api.Models;

public class User
{
    public Guid UserId { get; set; } = Guid.NewGuid();

    public string Username { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string PasswordHash { get; set; } = string.Empty;

    public bool IsVerified { get; set; } = false;

    public bool EmailConfirmed { get; set; }
    public string? EmailCodeHash { get; set; }
    public DateTime? EmailCodeExpiresAt { get; set; }
    public DateTime? EmailCodeSentAt { get; set; }
    public string? IdentityProvider { get; set; }
    public bool HasVerifiedIdentity => EmailConfirmed && IsVerified && !string.IsNullOrEmpty(IdentityProvider);

    public int TrustScore { get; set; } = 0;
}