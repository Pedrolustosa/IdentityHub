using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IdentityHub.Infrastructure.Persistence.Migrations;

public partial class HashRefreshTokens : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_RefreshTokens_Token",
            table: "RefreshTokens");

        migrationBuilder.DropColumn(
            name: "Token",
            table: "RefreshTokens");

        migrationBuilder.DropColumn(
            name: "ReplacedByToken",
            table: "RefreshTokens");

        migrationBuilder.AddColumn<DateTime>(
            name: "ReplacedAt",
            table: "RefreshTokens",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "ReplacedByTokenId",
            table: "RefreshTokens",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "TokenHash",
            table: "RefreshTokens",
            type: "TEXT",
            maxLength: 64,
            nullable: false,
            defaultValue: "");

        migrationBuilder.Sql(
            """
            UPDATE RefreshTokens
            SET TokenHash = lower(hex(randomblob(32))),
                RevokedAt = COALESCE(RevokedAt, CURRENT_TIMESTAMP),
                ReplacedByTokenId = NULL,
                ReplacedAt = NULL;
            UPDATE AspNetUsers
            SET TokenVersion = TokenVersion + 1;
            """);

        migrationBuilder.CreateIndex(
            name: "IX_RefreshTokens_ExpiresAt",
            table: "RefreshTokens",
            column: "ExpiresAt");

        migrationBuilder.CreateIndex(
            name: "IX_RefreshTokens_RevokedAt",
            table: "RefreshTokens",
            column: "RevokedAt");

        migrationBuilder.CreateIndex(
            name: "IX_RefreshTokens_TokenHash",
            table: "RefreshTokens",
            column: "TokenHash",
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_RefreshTokens_ExpiresAt",
            table: "RefreshTokens");

        migrationBuilder.DropIndex(
            name: "IX_RefreshTokens_RevokedAt",
            table: "RefreshTokens");

        migrationBuilder.DropIndex(
            name: "IX_RefreshTokens_TokenHash",
            table: "RefreshTokens");

        migrationBuilder.DropColumn(
            name: "ReplacedAt",
            table: "RefreshTokens");

        migrationBuilder.DropColumn(
            name: "ReplacedByTokenId",
            table: "RefreshTokens");

        migrationBuilder.DropColumn(
            name: "TokenHash",
            table: "RefreshTokens");

        migrationBuilder.AddColumn<string>(
            name: "ReplacedByToken",
            table: "RefreshTokens",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Token",
            table: "RefreshTokens",
            type: "TEXT",
            maxLength: 200,
            nullable: false,
            defaultValue: "");

        migrationBuilder.Sql(
            """
            UPDATE RefreshTokens
            SET Token = 'revoked:' || lower(hex(randomblob(32))),
                ReplacedByToken = NULL,
                RevokedAt = COALESCE(RevokedAt, CURRENT_TIMESTAMP);
            """);

        migrationBuilder.CreateIndex(
            name: "IX_RefreshTokens_Token",
            table: "RefreshTokens",
            column: "Token",
            unique: true);
    }
}
