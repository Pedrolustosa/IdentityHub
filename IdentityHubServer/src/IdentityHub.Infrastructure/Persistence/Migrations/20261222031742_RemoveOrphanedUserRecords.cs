using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IdentityHub.Infrastructure.Persistence.Migrations;

public partial class RemoveOrphanedUserRecords : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            DELETE FROM RefreshTokens WHERE UserId NOT IN (SELECT Id FROM AspNetUsers);
            DELETE FROM ApiKeys WHERE UserId NOT IN (SELECT Id FROM AspNetUsers);
            DELETE FROM AccessRequests WHERE RequesterId NOT IN (SELECT Id FROM AspNetUsers);
            UPDATE AccessRequests SET DeciderId = NULL
            WHERE DeciderId IS NOT NULL AND DeciderId NOT IN (SELECT Id FROM AspNetUsers);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
    }
}
