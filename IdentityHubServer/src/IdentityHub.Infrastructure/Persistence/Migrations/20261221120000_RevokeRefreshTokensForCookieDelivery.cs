using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IdentityHub.Infrastructure.Persistence.Migrations;

public partial class RevokeRefreshTokensForCookieDelivery : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            UPDATE RefreshTokens
            SET RevokedAt = CURRENT_TIMESTAMP
            WHERE RevokedAt IS NULL;
            UPDATE AspNetUsers
            SET TokenVersion = TokenVersion + 1;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
    }
}
