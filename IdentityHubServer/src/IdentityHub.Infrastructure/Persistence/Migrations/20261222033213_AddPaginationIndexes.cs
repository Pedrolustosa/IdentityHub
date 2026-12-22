using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IdentityHub.Infrastructure.Persistence.Migrations;

public partial class AddPaginationIndexes : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_AspNetUsers_FullName",
            table: "AspNetUsers",
            column: "FullName");

        migrationBuilder.CreateIndex(
            name: "IX_AccessRequests_CreatedAt",
            table: "AccessRequests",
            column: "CreatedAt");

        migrationBuilder.CreateIndex(
            name: "IX_AccessRequests_Status_CreatedAt",
            table: "AccessRequests",
            columns: new[] { "Status", "CreatedAt" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_AspNetUsers_FullName",
            table: "AspNetUsers");

        migrationBuilder.DropIndex(
            name: "IX_AccessRequests_CreatedAt",
            table: "AccessRequests");

        migrationBuilder.DropIndex(
            name: "IX_AccessRequests_Status_CreatedAt",
            table: "AccessRequests");
    }
}
