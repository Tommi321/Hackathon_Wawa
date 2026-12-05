using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Hackathon_Wawa.Api.Data;
using Hackathon_Wawa.Api.Models;
using Hackathon_Wawa.Api.Interfaces;
using Hackathon_Wawa.Shared.Dtos;

namespace Hackathon_Wawa.Api.Services;

public class AuthService
{
    private readonly AppDbContext _context;
    private readonly PasswordHasher<User> _passwordHasher;
    private readonly IIdentityVerificationService _verificationService;

    public AuthService(
        AppDbContext context,
        IIdentityVerificationService verificationService)
    {
        _context = context;
        _verificationService = verificationService;
        _passwordHasher = new PasswordHasher<User>();
    }

    // Rejestracja użytkownika
    public async Task<User> RegisterAsync(RegisterRequest request)
    {
        var email = request.Email.Trim().ToLowerInvariant();

        var exists = await _context.Users
            .AnyAsync(u => u.Email == email);

        if (exists)
        {
            throw new InvalidOperationException(
                "Użytkownik z tym adresem email już istnieje.");
        }

        var user = new User
        {
            Username = request.Username.Trim(),
            Email = email,
            IsVerified = false,
            TrustScore = 0
        };

        user.PasswordHash = _passwordHasher
            .HashPassword(user, request.Password);

        _context.Users.Add(user);
        await _context.SaveChangesAsync();

        return user;
    }

    // Logowanie użytkownika
    public async Task<User?> LoginAsync(LoginRequest request)
    {
        var email = request.Email.Trim().ToLowerInvariant();

        var user = await _context.Users
            .FirstOrDefaultAsync(u => u.Email == email);

        if (user == null)
        {
            return null;
        }

        var result = _passwordHasher.VerifyHashedPassword(
            user,
            user.PasswordHash,
            request.Password
        );

        if (result == PasswordVerificationResult.Failed)
        {
            return null;
        }

        if (result == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = _passwordHasher
                .HashPassword(user, request.Password);

            await _context.SaveChangesAsync();
        }

        return user;
    }

    // Weryfikacja tożsamości przez Authologic
    public async Task<User?> VerifyIdentityAsync(
        Guid userId,
        string conversationId)
    {
        var user = await _context.Users
            .FirstOrDefaultAsync(u => u.UserId == userId);

        if (user == null)
        {
            return null;
        }

        var isVerified = await _verificationService
            .CheckVerificationAsync(userId, conversationId);

        if (!isVerified)
        {
            return null;
        }

        user.IsVerified = true;

        await _context.SaveChangesAsync();

        return user;
    }
}