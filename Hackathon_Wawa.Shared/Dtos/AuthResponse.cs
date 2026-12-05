namespace Hackathon_Wawa.Shared.Dtos;

public record AuthResponse
{
    public string Token { get; init; } = string.Empty;
    public Guid UserId { get; init; }
    public string Username { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public bool IsVerified { get; init; }
    public int TrustScore { get; init; }
    public DateTime ExpiresAt { get; init; }
    public string? Message { get; init; }
}
