using Microsoft.Data.Sqlite;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Hackathon_Wawa.Api.Data;
using Hackathon_Wawa.Api.Models;
using Hackathon_Wawa.Shared.Dtos;

namespace Hackathon_Wawa.Api.Services;

public class AuthService
{
    private readonly AppDbContext _context;
    private readonly PasswordHasher<User> _passwordHasher;

    public AuthService(AppDbContext context)
    {
        _context = context;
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
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException error) when (error.InnerException is SqliteException { SqliteExtendedErrorCode: 2067 })
        {
            throw new InvalidOperationException("Użytkownik z tym adresem email już istnieje.", error);
        }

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

}
