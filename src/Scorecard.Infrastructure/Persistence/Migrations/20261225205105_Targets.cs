using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scorecard.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Targets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "target_years",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fiscal_year = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_target_years", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "month_targets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_year_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_month_targets", x => x.id);
                    table.ForeignKey(
                        name: "fk_month_targets_target_years_target_year_id",
                        column: x => x.target_year_id,
                        principalTable: "target_years",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "quarter_targets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_year_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quarter = table.Column<int>(type: "integer", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quarter_targets", x => x.id);
                    table.ForeignKey(
                        name: "fk_quarter_targets_target_years_target_year_id",
                        column: x => x.target_year_id,
                        principalTable: "target_years",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_month_targets_target_year_id",
                table: "month_targets",
                column: "target_year_id");

            migrationBuilder.CreateIndex(
                name: "ix_month_targets_tenant_id_period",
                table: "month_targets",
                columns: new[] { "tenant_id", "period" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_quarter_targets_target_year_id_quarter",
                table: "quarter_targets",
                columns: new[] { "target_year_id", "quarter" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_quarter_targets_tenant_id",
                table: "quarter_targets",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_target_years_tenant_id_fiscal_year",
                table: "target_years",
                columns: new[] { "tenant_id", "fiscal_year" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "month_targets");

            migrationBuilder.DropTable(
                name: "quarter_targets");

            migrationBuilder.DropTable(
                name: "target_years");
        }
    }
}
