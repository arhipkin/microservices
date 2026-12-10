using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Identity.Infrastructure.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class AddConfirmationThrottle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ConfirmationThrottles",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "text", nullable: false),
                    LastRequestedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConfirmationThrottles", x => x.UserId);
                });

            // The older schema did not retain a stable request timestamp. Start one pause at the upgrade.
            migrationBuilder.Sql("""
                INSERT INTO "ConfirmationThrottles" ("UserId", "LastRequestedAtUtc", "Version")
                SELECT "Id", statement_timestamp(), '00000000-0000-0000-0000-000000000000'
                FROM "AspNetUsers"
                WHERE NOT "EmailConfirmed";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConfirmationThrottles");
        }
    }
}
