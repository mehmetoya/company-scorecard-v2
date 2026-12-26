using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scorecard.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ExcelImport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "import_key",
                table: "quotes",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "import_key",
                table: "expenses",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string[]>(
                name: "tags",
                table: "customers",
                type: "character varying(30)[]",
                nullable: false,
                defaultValue: new string[0]);

            migrationBuilder.CreateIndex(
                name: "ix_quotes_tenant_id_import_key",
                table: "quotes",
                columns: new[] { "tenant_id", "import_key" },
                unique: true,
                filter: "import_key IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_expenses_tenant_id_import_key",
                table: "expenses",
                columns: new[] { "tenant_id", "import_key" },
                unique: true,
                filter: "import_key IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_quotes_tenant_id_import_key",
                table: "quotes");

            migrationBuilder.DropIndex(
                name: "ix_expenses_tenant_id_import_key",
                table: "expenses");

            migrationBuilder.DropColumn(
                name: "import_key",
                table: "quotes");

            migrationBuilder.DropColumn(
                name: "import_key",
                table: "expenses");

            migrationBuilder.DropColumn(
                name: "tags",
                table: "customers");
        }
    }
}
