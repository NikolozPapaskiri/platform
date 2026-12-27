using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Platform.Kernel.Persistence.Migrations
{
    /// <summary>
    /// Adds PostgreSQL Row-Level Security (RLS) for the outbox_handler_receipts table.
    ///
    /// Separate from AddRowLevelSecurity because this table is created later, by
    /// AddOutboxDispatching. The policy is the same: see AddRowLevelSecurity for why
    /// it uses NULLIF, FORCE and the scalar SELECT.
    ///
    /// The SQL is written out rather than shared through a helper: a helper that
    /// changed later would silently change what this migration does on a new database.
    /// </summary>
    public partial class AddReceiptRowLevelSecurity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER TABLE outbox_handler_receipts
                ENABLE ROW LEVEL SECURITY;
                """);

            migrationBuilder.Sql("""
                ALTER TABLE outbox_handler_receipts
                FORCE ROW LEVEL SECURITY;
                """);

            // "app.current_tenant_id" is set by TenantSessionInterceptor.
            // No tenant means NULL, which matches no row.
            migrationBuilder.Sql("""
                CREATE POLICY outbox_handler_receipts_tenant_isolation
                ON outbox_handler_receipts
                FOR ALL
                USING (
                    tenant_id = (
                        SELECT NULLIF(
                            current_setting('app.current_tenant_id', true),
                            ''
                        )::uuid
                    )
                )
                WITH CHECK (
                    tenant_id = (
                        SELECT NULLIF(
                            current_setting('app.current_tenant_id', true),
                            ''
                        )::uuid
                    )
                );
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP POLICY outbox_handler_receipts_tenant_isolation
                ON outbox_handler_receipts;
                """);

            migrationBuilder.Sql("""
                ALTER TABLE outbox_handler_receipts
                NO FORCE ROW LEVEL SECURITY;
                """);

            migrationBuilder.Sql("""
                ALTER TABLE outbox_handler_receipts
                DISABLE ROW LEVEL SECURITY;
                """);
        }
    }
}
