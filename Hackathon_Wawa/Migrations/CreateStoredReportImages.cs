using Hackathon_Wawa.Api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Hackathon_Wawa.Api.Migrations;

[DbContext(typeof(ReportDbContext))]
[Migration("20261206000003_CreateStoredReportImages")]
public class CreateStoredReportImages : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE StoredReportImages (
            Id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
            ReportId INTEGER NOT NULL REFERENCES StoredReports (Id) ON DELETE CASCADE,
            OperationId TEXT NOT NULL,
            Url TEXT NOT NULL,
            Size INTEGER NOT NULL,
            AddedAt TEXT NOT NULL,
            UNIQUE (ReportId, OperationId)
        );
        """);

    protected override void Down(MigrationBuilder migration) => migration.DropTable("StoredReportImages");
}
