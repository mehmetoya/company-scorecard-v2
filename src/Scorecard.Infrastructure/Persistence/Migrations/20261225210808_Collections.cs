using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scorecard.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Collections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "collected_by",
                table: "revenue_lines",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "collected_on",
                table: "revenue_lines",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "collection_note",
                table: "revenue_lines",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "split_from_id",
                table: "revenue_lines",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_revenue_lines_split_from_id",
                table: "revenue_lines",
                column: "split_from_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_revenue_lines_collected",
                table: "revenue_lines",
                sql: "(status = 'Collected' AND collected_on IS NOT NULL AND collected_by IS NOT NULL) OR (status <> 'Collected' AND collected_on IS NULL AND collected_by IS NULL AND collection_note IS NULL)");

            migrationBuilder.AddForeignKey(
                name: "fk_revenue_lines_revenue_lines_split_from_id",
                table: "revenue_lines",
                column: "split_from_id",
                principalTable: "revenue_lines",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_revenue_lines_revenue_lines_split_from_id",
                table: "revenue_lines");

            migrationBuilder.DropIndex(
                name: "ix_revenue_lines_split_from_id",
                table: "revenue_lines");

            migrationBuilder.DropCheckConstraint(
                name: "ck_revenue_lines_collected",
                table: "revenue_lines");

            migrationBuilder.DropColumn(
                name: "collected_by",
                table: "revenue_lines");

            migrationBuilder.DropColumn(
                name: "collected_on",
                table: "revenue_lines");

            migrationBuilder.DropColumn(
                name: "collection_note",
                table: "revenue_lines");

            migrationBuilder.DropColumn(
                name: "split_from_id",
                table: "revenue_lines");
        }
    }
}
