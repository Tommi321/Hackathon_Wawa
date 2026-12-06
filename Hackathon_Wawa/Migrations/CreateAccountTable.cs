using Hackathon_Wawa.Api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Hackathon_Wawa.Api.Migrations;

[DbContext(typeof(ReportDbContext))]
[Migration("20261205235959_CreateAccountTable")]
public class CreateAccountTable : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE IF NOT EXISTS Users (
            UserId TEXT NOT NULL PRIMARY KEY,
            Username TEXT NOT NULL,
            Email TEXT NOT NULL,
            PasswordHash TEXT NOT NULL,
            IsVerified INTEGER NOT NULL,
            TrustScore INTEGER NOT NULL
        );
        CREATE UNIQUE INDEX IF NOT EXISTS IX_Users_Email ON Users (Email);
        """);

    protected override void Down(MigrationBuilder migration) =>
        throw new NotSupportedException("The Users table can contain accounts from before migrations.");
}
