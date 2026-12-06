using Hackathon_Wawa.Api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Hackathon_Wawa.Api.Migrations;

[DbContext(typeof(ReportDbContext))]
[Migration("20261206000001_CreateClientVoteReceipts")]
public class CreateClientVoteReceipts : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE ClientVoteReceipts (
            ReportId INTEGER NOT NULL REFERENCES StoredReports (Id) ON DELETE CASCADE,
            OperationId TEXT NOT NULL,
            PRIMARY KEY (ReportId, OperationId)
        );
        """);

    protected override void Down(MigrationBuilder migration) => migration.DropTable("ClientVoteReceipts");
}
