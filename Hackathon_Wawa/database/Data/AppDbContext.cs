using Hackathon_Wawa.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Hackathon_Wawa.Api.Data;

public class AppDbContext : DbContext
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Incident> Incidents => Set<Incident>();
    public DbSet<Report> Reports => Set<Report>();
    public DbSet<ReportVote> ReportVotes => Set<ReportVote>();

    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasIndex(u => u.Username).IsUnique();
            entity.HasIndex(u => u.Email).IsUnique();
        });

        modelBuilder.Entity<Report>(entity =>
        {
            entity.HasIndex(r => r.ClientOperationId).IsUnique();

            entity.HasOne(r => r.User)
                  .WithMany(u => u.Reports)
                  .HasForeignKey(r => r.UserId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(r => r.Incident)
                  .WithMany(i => i.Reports)
                  .HasForeignKey(r => r.IncidentId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<ReportVote>(entity =>
        {
            entity.HasIndex(v => new { v.ReportId, v.UserId }).IsUnique();

            entity.HasOne(v => v.Report)
                  .WithMany(r => r.Votes)
                  .HasForeignKey(v => v.ReportId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(v => v.User)
                  .WithMany(u => u.Votes)
                  .HasForeignKey(v => v.UserId)
                  .OnDelete(DeleteBehavior.Restrict);
        });
    }
}