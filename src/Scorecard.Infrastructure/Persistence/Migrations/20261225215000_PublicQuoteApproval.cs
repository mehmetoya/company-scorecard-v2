using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scorecard.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PublicQuoteApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ip_address",
                table: "event_log",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "quote_approval_links",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quote_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quote_approval_links", x => x.id);
                    table.ForeignKey(
                        name: "fk_quote_approval_links_quotes_quote_id",
                        column: x => x.quote_id,
                        principalTable: "quotes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "quote_approvals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quote_id = table.Column<Guid>(type: "uuid", nullable: false),
                    link_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision_number = table.Column<int>(type: "integer", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    approver_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ip_address = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quote_approvals", x => x.id);
                    table.ForeignKey(
                        name: "fk_quote_approvals_quote_approval_links_link_id",
                        column: x => x.link_id,
                        principalTable: "quote_approval_links",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quote_approvals_quotes_quote_id",
                        column: x => x.quote_id,
                        principalTable: "quotes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_quote_approval_links_key_hash",
                table: "quote_approval_links",
                column: "key_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_quote_approval_links_quote_id",
                table: "quote_approval_links",
                column: "quote_id");

            migrationBuilder.CreateIndex(
                name: "ix_quote_approval_links_tenant_id_quote_id",
                table: "quote_approval_links",
                columns: new[] { "tenant_id", "quote_id" },
                unique: true,
                filter: "revoked_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_quote_approvals_link_id",
                table: "quote_approvals",
                column: "link_id");

            migrationBuilder.CreateIndex(
                name: "ix_quote_approvals_quote_id",
                table: "quote_approvals",
                column: "quote_id");

            migrationBuilder.CreateIndex(
                name: "ix_quote_approvals_tenant_id_quote_id",
                table: "quote_approvals",
                columns: new[] { "tenant_id", "quote_id" },
                unique: true);

            // BR-10, spec 0009 R-7: an approval is append-only in the database too, like the event log.
            migrationBuilder.Sql("""
                CREATE FUNCTION quote_approvals_append_only() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'quote_approvals is append-only' USING ERRCODE = 'restrict_violation';
                END;
                $$;
                CREATE TRIGGER quote_approvals_no_update_delete BEFORE UPDATE OR DELETE ON quote_approvals
                    FOR EACH ROW EXECUTE FUNCTION quote_approvals_append_only();
                CREATE TRIGGER quote_approvals_no_truncate BEFORE TRUNCATE ON quote_approvals
                    FOR EACH STATEMENT EXECUTE FUNCTION quote_approvals_append_only();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "quote_approvals");

            migrationBuilder.Sql("DROP FUNCTION quote_approvals_append_only();");

            migrationBuilder.DropTable(
                name: "quote_approval_links");

            migrationBuilder.DropColumn(
                name: "ip_address",
                table: "event_log");
        }
    }
}
