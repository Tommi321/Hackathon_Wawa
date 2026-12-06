using Hackathon_Wawa.Api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Hackathon_Wawa.Api.Migrations;

[DbContext(typeof(ReportDbContext))]
[Migration("20261206000000_CreateStoredReports")]
public class CreateStoredReports : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE StoredReports (
            Id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
            PublicId TEXT NOT NULL,
            CategoryId INTEGER NOT NULL,
            Latitude REAL NOT NULL,
            Longitude REAL NOT NULL,
            Description TEXT NOT NULL,
            PhotoUrl TEXT NULL,
            CreatedAt TEXT NOT NULL,
            UpdatedAt TEXT NOT NULL,
            ExpiresAt TEXT NOT NULL,
            ConfirmationsCount INTEGER NOT NULL,
            DenialsCount INTEGER NOT NULL
        );
        CREATE UNIQUE INDEX IX_StoredReports_PublicId ON StoredReports (PublicId);
        """);

    protected override void Down(MigrationBuilder migration) => migration.DropTable("StoredReports");
}
