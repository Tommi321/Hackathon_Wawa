using Hackathon_Wawa.Shared.Dtos;

namespace Hackathon_Wawa.Api.Services;

public interface IReportService
{
    Task<List<CategoryDto>> GetCategoriesAsync();
    Task<List<ReportDto>> GetActiveReportsAsync();
    Task<ReportDto?> CreateReportAsync(CreateReportRequest request);
    Task<ReportDto?> VoteAsync(Guid reportId, bool isConfirmed);
}