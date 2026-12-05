using Hackathon_Wawa.Shared.Dtos;

namespace Hackathon_Wawa.Api.Services;

public class InMemoryReportService : IReportService
{
    private readonly List<CategoryDto> _categories =
    [
        new() { Id = 1, Name = "Wypadek", IconKey = "car-crash", DefaultTtlMinutes = 60 },
        new() { Id = 2, Name = "Pożar", IconKey = "fire", DefaultTtlMinutes = 90 },
        new() { Id = 3, Name = "Utrudnienia drogowe", IconKey = "roadblock", DefaultTtlMinutes = 120 },
        new() { Id = 4, Name = "Zagrożenie pogodowe", IconKey = "storm", DefaultTtlMinutes = 180 }
    ];

    private readonly List<ReportDto> _reports =
    [
        new()
        {
            Id = Guid.NewGuid(),
            CategoryId = 1,
            CategoryName = "Wypadek",
            IconKey = "car-crash",
            Latitude = 52.2297,
            Longitude = 21.0122,
            Description = "Stłuczka na rondzie Dmowskiego, zablokowany prawy pas.",
            CreatedAt = DateTime.UtcNow.AddMinutes(-10),
            ExpiresAt = DateTime.UtcNow.AddMinutes(50),
            ConfirmationsCount = 3,
            DenialsCount = 0
        },
        new()
        {
            Id = Guid.NewGuid(),
            CategoryId = 3,
            CategoryName = "Utrudnienia drogowe",
            IconKey = "roadblock",
            Latitude = 52.2370,
            Longitude = 21.0450,
            Description = "Awaria świateł przy Stadionie Narodowym.",
            CreatedAt = DateTime.UtcNow.AddMinutes(-5),
            ExpiresAt = DateTime.UtcNow.AddMinutes(115),
            ConfirmationsCount = 1,
            DenialsCount = 0
        }
    ];

    public Task<List<CategoryDto>> GetCategoriesAsync() => Task.FromResult(_categories);

    public Task<List<ReportDto>> GetActiveReportsAsync()
    {
        var active = _reports.Where(r => r.ExpiresAt > DateTime.UtcNow).ToList();
        return Task.FromResult(active);
    }

    public Task<ReportDto?> CreateReportAsync(CreateReportRequest request)
    {
        var category = _categories.FirstOrDefault(c => c.Id == request.CategoryId);
        if (category is null) return Task.FromResult<ReportDto?>(null);

        var now = DateTime.UtcNow;
        var report = new ReportDto
        {
            Id = Guid.NewGuid(),
            CategoryId = category.Id,
            CategoryName = category.Name,
            IconKey = category.IconKey,
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            Description = request.Description,
            PhotoUrl = request.PhotoUrl,
            CreatedAt = now,
            ExpiresAt = now.AddMinutes(category.DefaultTtlMinutes),
            ConfirmationsCount = 1,
            DenialsCount = 0
        };

        _reports.Add(report);
        return Task.FromResult<ReportDto?>(report);
    }

    public Task<ReportDto?> VoteAsync(Guid reportId, bool isConfirmed)
    {
        var index = _reports.FindIndex(r => r.Id == reportId);
        if (index == -1) return Task.FromResult<ReportDto?>(null);

        var existing = _reports[index];
        var updated = existing with
        {
            ConfirmationsCount = isConfirmed ? existing.ConfirmationsCount + 1 : existing.ConfirmationsCount,
            DenialsCount = !isConfirmed ? existing.DenialsCount + 1 : existing.DenialsCount,
            ExpiresAt = isConfirmed ? existing.ExpiresAt.AddMinutes(15) : existing.ExpiresAt.AddMinutes(-15)
        };

        _reports[index] = updated;
        return Task.FromResult<ReportDto?>(updated);
    }
}