using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IdentityHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOpenAccessRequestUniqueIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                CREATE TEMP TABLE "RepeatedAccessRequests" AS
                SELECT "Id", "RequesterId", "Overdue", "Status"
                FROM (
                    SELECT "Id", "RequesterId", "Overdue", "Status", ROW_NUMBER() OVER (
                        PARTITION BY "RequesterId", "RoleId" ORDER BY "Overdue", "CreatedAt", "Id") AS "Position"
                    FROM (
                        SELECT "Id", "RequesterId", "RoleId", "Status", "CreatedAt",
                            "Status" = 'Approved' AND "GrantExpiresAt" IS NOT NULL
                                AND "GrantExpiresAt" <= strftime('%Y-%m-%d %H:%M:%f', 'now') AS "Overdue"
                        FROM "AccessRequests"
                        WHERE "Status" IN ('Pending', 'Approved')))
                WHERE "Position" > 1;

                UPDATE "AspNetUsers" SET "TokenVersion" = "TokenVersion" + 1
                WHERE "Id" IN (SELECT "RequesterId" FROM "RepeatedAccessRequests" WHERE "Status" = 'Approved');

                UPDATE "AccessRequests" SET "Status" = 'Expired', "EndedAt" = "GrantExpiresAt"
                WHERE "Id" IN (SELECT "Id" FROM "RepeatedAccessRequests" WHERE "Overdue");

                UPDATE "AccessRequests"
                SET "Status" = CASE "Status" WHEN 'Pending' THEN 'Cancelled' ELSE 'Revoked' END,
                    "EndedAt" = strftime('%Y-%m-%d %H:%M:%f', 'now')
                WHERE "Id" IN (SELECT "Id" FROM "RepeatedAccessRequests" WHERE NOT "Overdue");

                DROP TABLE "RepeatedAccessRequests";
                """);

            migrationBuilder.CreateIndex(
                name: "IX_AccessRequests_RequesterId_RoleId",
                table: "AccessRequests",
                columns: new[] { "RequesterId", "RoleId" },
                unique: true,
                filter: "\"Status\" IN ('Pending', 'Approved')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AccessRequests_RequesterId_RoleId",
                table: "AccessRequests");
        }
    }
}
