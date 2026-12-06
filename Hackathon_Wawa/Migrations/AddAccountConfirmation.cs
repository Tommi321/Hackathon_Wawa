using Hackathon_Wawa.Api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Hackathon_Wawa.Api.Migrations;

[DbContext(typeof(ReportDbContext))]
[Migration("20261206000005_AddAccountConfirmation")]
public class AddAccountConfirmation : Migration
{
    protected override void Up(MigrationBuilder migration)
    {
        migration.AddColumn<bool>("EmailConfirmed", "Users", nullable: false, defaultValue: false);
        migration.AddColumn<string>("EmailCodeHash", "Users", nullable: true);
        migration.AddColumn<DateTime>("EmailCodeExpiresAt", "Users", nullable: true);
        migration.AddColumn<DateTime>("EmailCodeSentAt", "Users", nullable: true);
        migration.AddColumn<string>("IdentityProvider", "Users", nullable: true);
    }

    protected override void Down(MigrationBuilder migration)
    {
        migration.Sql("""
            ALTER TABLE Users DROP COLUMN IdentityProvider;
            ALTER TABLE Users DROP COLUMN EmailCodeSentAt;
            ALTER TABLE Users DROP COLUMN EmailCodeExpiresAt;
            ALTER TABLE Users DROP COLUMN EmailCodeHash;
            ALTER TABLE Users DROP COLUMN EmailConfirmed;
            """);
    }
}
