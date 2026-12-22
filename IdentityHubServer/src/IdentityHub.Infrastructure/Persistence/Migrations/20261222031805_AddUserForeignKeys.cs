using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IdentityHub.Infrastructure.Persistence.Migrations;
public partial class AddUserForeignKeys : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_AccessRequests_DeciderId",
            table: "AccessRequests",
            column: "DeciderId");

        migrationBuilder.AddForeignKey(
            name: "FK_AccessRequests_AspNetUsers_DeciderId",
            table: "AccessRequests",
            column: "DeciderId",
            principalTable: "AspNetUsers",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_AccessRequests_AspNetUsers_RequesterId",
            table: "AccessRequests",
            column: "RequesterId",
            principalTable: "AspNetUsers",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_ApiKeys_AspNetUsers_UserId",
            table: "ApiKeys",
            column: "UserId",
            principalTable: "AspNetUsers",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_RefreshTokens_AspNetUsers_UserId",
            table: "RefreshTokens",
            column: "UserId",
            principalTable: "AspNetUsers",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_AccessRequests_AspNetUsers_DeciderId",
            table: "AccessRequests");

        migrationBuilder.DropForeignKey(
            name: "FK_AccessRequests_AspNetUsers_RequesterId",
            table: "AccessRequests");

        migrationBuilder.DropForeignKey(
            name: "FK_ApiKeys_AspNetUsers_UserId",
            table: "ApiKeys");

        migrationBuilder.DropForeignKey(
            name: "FK_RefreshTokens_AspNetUsers_UserId",
            table: "RefreshTokens");

        migrationBuilder.DropIndex(
            name: "IX_AccessRequests_DeciderId",
            table: "AccessRequests");
    }
}
