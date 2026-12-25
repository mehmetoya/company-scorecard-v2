using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scorecard.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LoginThrottlePending : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "pending_count",
                table: "login_throttle",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "pending_count",
                table: "login_throttle");
        }
    }
}
