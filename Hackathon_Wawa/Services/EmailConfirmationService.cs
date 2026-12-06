using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Hackathon_Wawa.Api.Data;
using Hackathon_Wawa.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Hackathon_Wawa.Api.Services;

public class EmailConfirmationService(AppDbContext db, ConfirmationMail mail, ILogger<EmailConfirmationService> logger)
{
    public async Task<string> SendAsync(User user)
    {
        var now = DateTime.UtcNow;
        var retryAfter = now.AddMinutes(-1);
        var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(6));
        var hash = Hash(user.UserId, code);
        var sent = await db.Users
            .Where(item => item.UserId == user.UserId && !item.EmailConfirmed &&
                (item.EmailCodeSentAt == null || item.EmailCodeSentAt < retryAfter))
            .ExecuteUpdateAsync(update => update
                .SetProperty(item => item.EmailCodeHash, hash)
                .SetProperty(item => item.EmailCodeSentAt, now)
                .SetProperty(item => item.EmailCodeExpiresAt, now.AddMinutes(30)));

        if (sent == 0)
            return "Na kolejny kod poczekaj minutę.";

        try
        {
            return await mail.SendAsync(user.Email, code)
                ? "Kod potwierdzający został wysłany."
                : "SMTP jest nieskonfigurowane. Wiadomość testowa z kodem została zapisana lokalnie.";
        }
        catch (Exception error) when (error is SmtpException or IOException or UnauthorizedAccessException or FormatException)
        {
            logger.LogWarning("Wysyłka potwierdzenia nie powiodła się ({ErrorType}).", error.GetType().Name);
            await db.Users.Where(item => item.UserId == user.UserId && item.EmailCodeHash == hash)
                .ExecuteUpdateAsync(update => update
                    .SetProperty(item => item.EmailCodeHash, (string?)null)
                    .SetProperty(item => item.EmailCodeSentAt, (DateTime?)null)
                    .SetProperty(item => item.EmailCodeExpiresAt, (DateTime?)null));
            return "Nie udało się wysłać kodu. Możesz zamówić go ponownie z ekranu konta.";
        }
    }

    public async Task<bool> ConfirmAsync(Guid userId, string code)
    {
        var hash = Hash(userId, code.Trim().ToUpperInvariant());
        var now = DateTime.UtcNow;
        var confirmed = await db.Users
            .Where(user => user.UserId == userId && !user.EmailConfirmed &&
                user.EmailCodeHash == hash && user.EmailCodeExpiresAt > now)
            .ExecuteUpdateAsync(update => update
                .SetProperty(user => user.EmailConfirmed, true)
                .SetProperty(user => user.EmailCodeHash, (string?)null)
                .SetProperty(user => user.EmailCodeExpiresAt, (DateTime?)null));
        return confirmed == 1;
    }

    private static string Hash(Guid userId, string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{userId:D}:{code}")));
}
