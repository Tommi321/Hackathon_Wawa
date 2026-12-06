using Hackathon_Wawa.Shared.Dtos;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using Hackathon_Wawa.Api.Models;

namespace Hackathon_Wawa.Api.Services;

public class TokenService
{
    private readonly IConfiguration _configuration;

    public TokenService(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public AuthResponse CreateResponse(User user, string? message = null)
    {
        // JWT zapisuje czas z dokładnością do sekundy; DTO zwraca tę samą datę.
        var expiresAt = DateTimeOffset.FromUnixTimeSeconds(
            DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds()).UtcDateTime;
        return new AuthResponse
        {
            Token = GenerateToken(user, expiresAt),
            UserId = user.UserId,
            Username = user.Username,
            Email = user.Email,
            IsVerified = user.HasVerifiedIdentity,
            TrustScore = user.TrustScore,
            ExpiresAt = expiresAt,
            Message = message
        };
    }

    public string GenerateToken(User user) => GenerateToken(user, DateTime.UtcNow.AddHours(1));

    private string GenerateToken(User user, DateTime expiresAt)
    {
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub,
                user.UserId.ToString()),

            new Claim(JwtRegisteredClaimNames.Email,
                user.Email),

            new Claim("username", user.Username),

            new Claim("email_confirmed", user.EmailConfirmed ? "true" : "false"),
            new Claim("identity_verified",
                user.HasVerifiedIdentity ? "true" : "false"),

            new Claim(JwtRegisteredClaimNames.Jti,
                Guid.NewGuid().ToString())
        };

        var key = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes(
                _configuration["Jwt:Key"]
                ?? throw new InvalidOperationException(
                    "Brak klucza JWT.")
            )
        );

        var credentials = new SigningCredentials(
            key,
            SecurityAlgorithms.HmacSha256
        );

        var token = new JwtSecurityToken(
            issuer: _configuration["Jwt:Issuer"],
            audience: _configuration["Jwt:Audience"],
            claims: claims,
            expires: expiresAt,
            signingCredentials: credentials
        );

        return new JwtSecurityTokenHandler()
            .WriteToken(token);
    }
}
