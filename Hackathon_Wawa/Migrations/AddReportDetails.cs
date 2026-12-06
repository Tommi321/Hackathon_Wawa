using Hackathon_Wawa.Api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Hackathon_Wawa.Api.Migrations;

[DbContext(typeof(ReportDbContext))]
[Migration("20261206000007_AddReportDetails")]
public class AddReportDetails : Migration
{
    protected override void Up(MigrationBuilder migration)
    {
        migration.AddColumn<string>("Adres", "StoredReports", nullable: true);
        migration.AddColumn<int>("DokladnoscM", "StoredReports", nullable: true);
        migration.AddColumn<string>("ZagrozenieZycia", "StoredReports", nullable: true);
        migration.AddColumn<DateTime>("ObservedAt", "StoredReports", nullable: true);
    }

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        ALTER TABLE StoredReports DROP COLUMN ObservedAt;
        ALTER TABLE StoredReports DROP COLUMN ZagrozenieZycia;
        ALTER TABLE StoredReports DROP COLUMN DokladnoscM;
        ALTER TABLE StoredReports DROP COLUMN Adres;
        """);
}
