using System;

namespace Hackathon_Wawa.Api.Models;

public class User
{
    public Guid UserId { get; set; } = Guid.NewGuid();

    public string Username { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string PasswordHash { get; set; } = string.Empty;

    public bool IsVerified { get; set; } = false;

    public int TrustScore { get; set; } = 0;
}