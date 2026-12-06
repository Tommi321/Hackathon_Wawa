using Hackathon_Wawa.Api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Hackathon_Wawa.Api.Migrations;

[DbContext(typeof(ReportDbContext))]
[Migration("20261206000004_CreateClientVotesAndAbuseReports")]
public class CreateClientVotesAndAbuseReports : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE ClientVotes (
            Id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
            ReportId INTEGER NOT NULL REFERENCES StoredReports (Id) ON DELETE CASCADE,
            UserId INTEGER NOT NULL REFERENCES ClientUserIds (Id) ON DELETE CASCADE,
            OperationId TEXT NOT NULL,
            IsConfirmed INTEGER NOT NULL,
            VotedAt TEXT NOT NULL,
            UNIQUE (ReportId, UserId)
        );

        CREATE TABLE ClientAbuseReports (
            ReportId INTEGER NOT NULL REFERENCES StoredReports (Id) ON DELETE CASCADE,
            UserId INTEGER NOT NULL REFERENCES ClientUserIds (Id) ON DELETE CASCADE,
            OperationId TEXT NOT NULL,
            Reason TEXT NOT NULL,
            Description TEXT NULL,
            MediaId INTEGER NULL REFERENCES StoredReportImages (Id) ON DELETE SET NULL,
            CreatedAt TEXT NOT NULL,
            PRIMARY KEY (ReportId, UserId, OperationId)
        );
        """);

    protected override void Down(MigrationBuilder migration)
    {
        migration.DropTable("ClientAbuseReports");
        migration.DropTable("ClientVotes");
    }
}
