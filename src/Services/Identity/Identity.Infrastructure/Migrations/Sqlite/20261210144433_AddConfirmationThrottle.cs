using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Identity.Infrastructure.Migrations.Sqlite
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
                    UserId = table.Column<string>(type: "TEXT", nullable: false),
                    LastRequestedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Version = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConfirmationThrottles", x => x.UserId);
                });

            // The older schema did not retain a stable request timestamp. Start one pause at the upgrade.
            migrationBuilder.Sql("""
                INSERT INTO "ConfirmationThrottles" ("UserId", "LastRequestedAtUtc", "Version")
                SELECT "Id", strftime('%Y-%m-%d %H:%M:%f', 'now'), '00000000-0000-0000-0000-000000000000'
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
