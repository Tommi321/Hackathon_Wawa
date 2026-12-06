using Hackathon_Wawa.Api.Data;
using Hackathon_Wawa.Api.Models;
using Hackathon_Wawa.Shared.Dtos;
using Microsoft.EntityFrameworkCore;

namespace Hackathon_Wawa.Api.Services;

public class SqliteReportService(ReportDbContext db) : IReportService
{
    public const int UnverifiedReportLimit = 3;
    private static readonly List<CategoryDto> Categories =
    [
<<<<<<< HEAD
        new() { Id = 1, Name = "Wypadek", IconKey = "car-crash", DefaultTtlMinutes = 60 },
        new() { Id = 2, Name = "Pożar", IconKey = "fire", DefaultTtlMinutes = 90 },
        new() { Id = 3, Name = "Utrudnienia drogowe", IconKey = "roadblock", DefaultTtlMinutes = 120 },
        new() { Id = 4, Name = "Zagrożenie pogodowe", IconKey = "storm", DefaultTtlMinutes = 180 },
        new() { Id = 5, Name = "Wyciek chemiczny", IconKey = "exclamation-diamond", DefaultTtlMinutes = 120 },
        new() { Id = 6, Name = "Zalany wiadukt", IconKey = "water", DefaultTtlMinutes = 120 }
=======
        new() { Id = 1, Name = "Wypadek", IconKey = "car-crash", DefaultTtlMinutes = 60, HazardKind = "Statyczne", DefaultRadiusM = 60 },
        new() { Id = 2, Name = "Pożar", IconKey = "fire", DefaultTtlMinutes = 90, HazardKind = "Pozar", DefaultRadiusM = 150 },
        new() { Id = 3, Name = "Utrudnienia drogowe", IconKey = "roadblock", DefaultTtlMinutes = 120, HazardKind = "Statyczne", DefaultRadiusM = 80 },
        new() { Id = 4, Name = "Zagrożenie pogodowe", IconKey = "storm", DefaultTtlMinutes = 180, HazardKind = "Brak", DefaultRadiusM = 1000 },
        new() { Id = 5, Name = "Wyciek chemiczny / gaz", IconKey = "chemical", DefaultTtlMinutes = 180, HazardKind = "Chemiczne", DefaultRadiusM = 300 },
        new() { Id = 6, Name = "Zalany wiadukt / podtopienie", IconKey = "flood", DefaultTtlMinutes = 240, HazardKind = "Zalanie", DefaultRadiusM = 120 }
>>>>>>> 21ba162 (dodanie funkcjii)
    ];

    public Task<List<CategoryDto>> GetCategoriesAsync() => Task.FromResult(Categories.ToList());

    public async Task<List<ReportDto>> GetActiveReportsAsync()
    {
        var reports = await db.StoredReports.AsNoTracking()
            .Where(report => report.ExpiresAt > DateTime.UtcNow)
            .ToListAsync();
        return reports.Select(ToDto).ToList();
    }

    public async Task<ReportDto?> CreateReportAsync(CreateReportRequest request)
    {
        var report = await CreateAsync(Guid.NewGuid(), request);
        return report is null ? null : ToDto(report);
    }

    public bool IsReportCategory(int categoryId) => Categories.Any(category => category.Id == categoryId);

    public async Task<StoredReport?> CreateAsync(Guid publicId, CreateReportRequest request, int? authorId = null,
        bool limitUnverified = false)
    {
        var category = Categories.Find(category => category.Id == request.CategoryId);
        if (category is null)
            return null;

        var now = DateTime.UtcNow;
        var expires = now.AddMinutes(category.DefaultTtlMinutes);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO StoredReports (PublicId, AuthorId, CategoryId, Latitude, Longitude, Description, PhotoUrl,
                CreatedAt, UpdatedAt, ExpiresAt, ConfirmationsCount, DenialsCount)
            SELECT {publicId}, {authorId}, {request.CategoryId}, {request.Latitude}, {request.Longitude},
                {request.Description}, {request.PhotoUrl}, {now}, {now}, {expires}, 1, 0
            WHERE NOT {limitUnverified} OR
                (SELECT COUNT(*) FROM StoredReports WHERE AuthorId = {authorId}) < {UnverifiedReportLimit}
            ON CONFLICT (PublicId) DO NOTHING
            """);

        return await db.StoredReports.AsNoTracking().SingleOrDefaultAsync(report => report.PublicId == publicId);
    }

    public async Task<ReportDto?> VoteAsync(Guid reportId, bool isConfirmed)
    {
        var now = DateTime.UtcNow;
        var minutes = isConfirmed ? 15 : -15;
        var confirmations = isConfirmed ? 1 : 0;
        var denials = isConfirmed ? 0 : 1;
        var affected = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE StoredReports
            SET ConfirmationsCount = ConfirmationsCount + {confirmations},
                DenialsCount = DenialsCount + {denials},
                ExpiresAt = strftime('%Y-%m-%d %H:%M:%f', ExpiresAt, printf('%+d minutes', {minutes})),
                UpdatedAt = {now}
            WHERE PublicId = {reportId}
            """);

        if (affected == 0)
            return null;

        return ToDto(await db.StoredReports.AsNoTracking().SingleAsync(report => report.PublicId == reportId));
    }

    private static ReportDto ToDto(StoredReport report)
    {
        var category = Categories.Single(category => category.Id == report.CategoryId);
        return new ReportDto
        {
            Id = report.PublicId,
            CategoryId = report.CategoryId,
            CategoryName = category.Name,
            IconKey = category.IconKey,
            Latitude = report.Latitude,
            Longitude = report.Longitude,
            Description = report.Description,
            PhotoUrl = report.PhotoUrl,
            CreatedAt = DateTime.SpecifyKind(report.CreatedAt, DateTimeKind.Utc),
            ExpiresAt = DateTime.SpecifyKind(report.ExpiresAt, DateTimeKind.Utc),
            ConfirmationsCount = report.ConfirmationsCount,
            DenialsCount = report.DenialsCount
        };
    }
}
