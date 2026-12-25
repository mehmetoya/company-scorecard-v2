using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scorecard.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ExpensesAndCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "expense_categories",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    name_key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    default_order = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_expense_categories", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "expenses",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    recurrence = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    last_month = table.Column<DateOnly>(type: "date", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_expenses", x => x.id);
                    table.CheckConstraint("ck_expenses_amount_positive", "amount > 0");
                    table.ForeignKey(
                        name: "fk_expenses_expense_categories_category_id",
                        column: x => x.category_id,
                        principalTable: "expense_categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_expense_categories_tenant_id_name_key",
                table: "expense_categories",
                columns: new[] { "tenant_id", "name_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_expenses_category_id",
                table: "expenses",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "ix_expenses_tenant_id_date",
                table: "expenses",
                columns: new[] { "tenant_id", "date" });

            // Spec 0008 R-3 (plan 0008, R-1): the starting categories. One list, given to every organization
            // there is now and, by the trigger, to every later one in the transaction that adds it.
            // name_key holds what TurkishText.Fold makes of the name.
            migrationBuilder.Sql("""
                CREATE FUNCTION add_default_expense_categories(organization_id uuid) RETURNS void LANGUAGE sql AS $$
                    INSERT INTO expense_categories (id, tenant_id, name, name_key, default_order)
                    SELECT uuidv7(), organization_id, d.name, d.name_key, d.default_order
                    FROM (VALUES
                        ('Personel', 'personel', 1),
                        ('Kira', 'kira', 2),
                        ('Pazarlama', 'pazarlama', 3),
                        ('Yazılım', 'yazılım', 4),
                        ('Vergi ve SGK', 'vergi ve sgk', 5),
                        ('Diğer', 'diğer', 6)) AS d (name, name_key, default_order);
                $$;
                CREATE FUNCTION organizations_default_expense_categories() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    PERFORM add_default_expense_categories(NEW.id);
                    RETURN NULL;
                END;
                $$;
                CREATE TRIGGER organizations_default_expense_categories AFTER INSERT ON organizations
                    FOR EACH ROW EXECUTE FUNCTION organizations_default_expense_categories();
                DO $$
                BEGIN
                    PERFORM add_default_expense_categories(id) FROM organizations;
                END;
                $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER organizations_default_expense_categories ON organizations;
                DROP FUNCTION organizations_default_expense_categories();
                DROP FUNCTION add_default_expense_categories(uuid);
                """);

            migrationBuilder.DropTable(
                name: "expenses");

            migrationBuilder.DropTable(
                name: "expense_categories");
        }
    }
}
