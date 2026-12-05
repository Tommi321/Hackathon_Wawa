using Microsoft.EntityFrameworkCore;
using Hackathon_Wawa.Api.Data;
using Hackathon_Wawa.Api.Interfaces;

namespace Hackathon_Wawa.Api.Services;

public class ReputationService : IReputationService
{
    private readonly AppDbContext _context;

    public ReputationService(AppDbContext context)
    {
        _context = context;
    }

    public async Task AddScoreAsync(Guid userId, int delta)
    {
        var affectedRows = await _context.Users
            .Where(u => u.UserId == userId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(
                    u => u.TrustScore,
                    u => u.TrustScore + delta));

        if (affectedRows == 0)
        {
            throw new KeyNotFoundException(
                "Nie znaleziono użytkownika.");
        }
    }
}