using Hackathon_Wawa.Api.Data;
using Hackathon_Wawa.Api.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hackathon_Wawa.Api.Controllers;

[ApiController]
[Authorize("AccountSession")]
public class ClientAccountController(AppDbContext db, ICurrentUserService currentUser, IConfiguration configuration) : ControllerBase
{
    [HttpGet("/api/uzytkownicy")]
    public async Task<IActionResult> Users()
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(user => user.UserId == currentUser.UserId);
        if (user is null)
            return NotFound();

        var id = await GetIdAsync(db, user.UserId);
        return Ok(new[] { new
        {
            Id = id,
            Nick = user.Username,
            TozsamoscPotwierdzona = user.HasVerifiedIdentity,
            EmailPotwierdzony = user.EmailConfirmed,
            AdresEmail = user.Email,
            Rola = IsModerator(configuration, user.UserId) ? "Moderator" : "Mieszkaniec",
            PunktyWiarygodnosci = user.TrustScore
        } });
    }

    [Authorize]
    [HttpGet("/api/konto")]
    public async Task<IActionResult> Account()
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(user => user.UserId == currentUser.UserId);
        if (user is null)
            return NotFound();

        return Ok(new
        {
            UzytkownikId = await GetIdAsync(db, user.UserId),
            TozsamoscPotwierdzona = user.HasVerifiedIdentity,
            EmailPotwierdzony = user.EmailConfirmed,
            AdresEmail = user.Email
        });
    }

    internal static async Task<int> GetIdAsync(AppDbContext db, Guid userId)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO ClientUserIds (UserId)
            SELECT UserId FROM Users WHERE UserId = {userId}
            ON CONFLICT (UserId) DO NOTHING
            """);
        return await db.Database.SqlQuery<int>($"SELECT Id AS Value FROM ClientUserIds WHERE UserId = {userId}").SingleOrDefaultAsync();
    }

    internal static bool IsModerator(IConfiguration config, Guid userId) => userId != Guid.Empty &&
        config.GetSection("Moderation:ModeratorUserIds").GetChildren()
            .Any(item => Guid.TryParse(item.Value, out var configured) && configured == userId);
}
