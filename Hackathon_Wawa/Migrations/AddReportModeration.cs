using Hackathon_Wawa.Api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Hackathon_Wawa.Api.Migrations;

[DbContext(typeof(ReportDbContext))]
[Migration("20261206000007_AddReportModeration")]
public sealed class AddReportModeration : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        ALTER TABLE StoredReports ADD COLUMN ModerationStatus TEXT NULL;
        ALTER TABLE StoredReports ADD COLUMN AssessmentScale TEXT NULL;
        ALTER TABLE StoredReports ADD COLUMN AssessmentImpact TEXT NULL;
        ALTER TABLE StoredReports ADD COLUMN AssessmentTrend TEXT NULL;
        ALTER TABLE StoredReportImages ADD COLUMN ModerationStatus TEXT NOT NULL DEFAULT 'Oczekuje';
        CREATE TABLE ReportDecisions (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            ReportId INTEGER NOT NULL REFERENCES StoredReports(Id),
            ModeratorId INTEGER NOT NULL,
            Action TEXT NOT NULL,
            Details TEXT NULL,
            CreatedAt TEXT NOT NULL
        );
        CREATE INDEX IX_ReportDecisions_ReportId ON ReportDecisions(ReportId);
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DROP TABLE ReportDecisions;
        ALTER TABLE StoredReportImages DROP COLUMN ModerationStatus;
        ALTER TABLE StoredReports DROP COLUMN ModerationStatus;
        ALTER TABLE StoredReports DROP COLUMN AssessmentScale;
        ALTER TABLE StoredReports DROP COLUMN AssessmentImpact;
        ALTER TABLE StoredReports DROP COLUMN AssessmentTrend;
        """);
}
