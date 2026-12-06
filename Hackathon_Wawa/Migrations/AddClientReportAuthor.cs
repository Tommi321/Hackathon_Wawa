using Hackathon_Wawa.Api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Hackathon_Wawa.Api.Migrations;

[DbContext(typeof(ReportDbContext))]
[Migration("20261206000002_AddClientReportAuthor")]
public class AddClientReportAuthor : Migration
{
    protected override void Up(MigrationBuilder migration)
    {
        migration.Sql("""
            CREATE TABLE ClientUserIds (
                Id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                UserId TEXT NOT NULL UNIQUE REFERENCES Users (UserId) ON DELETE CASCADE
            );
            """);
        migration.AddColumn<int>("AuthorId", "StoredReports", nullable: true);

    }

    protected override void Down(MigrationBuilder migration)
    {
        migration.DropTable("ClientUserIds");
        migration.Sql("ALTER TABLE StoredReports DROP COLUMN AuthorId;");
    }
}
