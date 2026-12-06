using Hackathon_Wawa.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Hackathon_Wawa.Api.Data;

public class ReportDbContext(DbContextOptions<ReportDbContext> options) : DbContext(options)
{
    public DbSet<ClientVote> ClientVotes => Set<ClientVote>();
    public DbSet<StoredReport> StoredReports => Set<StoredReport>();
    public DbSet<StoredReportImage> StoredReportImages => Set<StoredReportImage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ClientVote>().HasIndex(vote => new { vote.ReportId, vote.UserId }).IsUnique();
        modelBuilder.Entity<StoredReport>().HasIndex(report => report.PublicId).IsUnique();
        modelBuilder.Entity<StoredReportImage>().HasIndex(image => new { image.ReportId, image.OperationId }).IsUnique();
        modelBuilder.Entity<StoredReportImage>().HasOne<StoredReport>().WithMany()
            .HasForeignKey(image => image.ReportId);
    }
}
