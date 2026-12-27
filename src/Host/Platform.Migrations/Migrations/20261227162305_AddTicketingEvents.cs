using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Platform.Migrations
{
    /// <summary>
    /// Adds the ticketing pack's events, performances and ticket types, each with row-level security.
    /// The policy is the same as in AddRowLevelSecurity, which explains it, and is written out for each
    /// table: a shared helper that changed later would change what this migration does.
    /// </summary>
    public partial class AddTicketingEvents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ticketing_events",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    slug = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ticketing_events", x => x.id);
                    table.UniqueConstraint("ak_ticketing_events_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_name_not_blank", "btrim(name) <> ''");
                    table.CheckConstraint("ck_slug_format", "slug COLLATE \"C\" ~ '^[a-z0-9]+(-[a-z0-9]+)*$'");
                    table.CheckConstraint("ck_status_known", "status IN ('Draft', 'Published')");
                    table.CheckConstraint("ck_tenant_id_not_empty", "tenant_id <> '00000000-0000-0000-0000-000000000000'");
                });

            migrationBuilder.CreateTable(
                name: "ticketing_performances",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    time_zone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    venue = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ticketing_performances", x => x.id);
                    table.UniqueConstraint("ak_ticketing_performances_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_currency_format", "currency COLLATE \"C\" ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_tenant_id_not_empty", "tenant_id <> '00000000-0000-0000-0000-000000000000'");
                    table.CheckConstraint("ck_time_zone_known", "(TIMESTAMPTZ '2000-01-01 00:00:00+00' AT TIME ZONE time_zone) IS NOT NULL");
                    table.CheckConstraint("ck_venue_not_blank", "btrim(venue) <> ''");
                    table.ForeignKey(
                        name: "fk_ticketing_performances_ticketing_events_tenant_id_event_id",
                        columns: x => new { x.tenant_id, x.event_id },
                        principalTable: "ticketing_events",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ticketing_ticket_types",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    performance_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    price_minor = table.Column<long>(type: "bigint", nullable: false),
                    capacity = table.Column<int>(type: "integer", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ticketing_ticket_types", x => x.id);
                    table.CheckConstraint("ck_capacity_positive", "capacity > 0");
                    table.CheckConstraint("ck_name_not_blank", "btrim(name) <> ''");
                    table.CheckConstraint("ck_price_positive", "price_minor > 0");
                    table.CheckConstraint("ck_tenant_id_not_empty", "tenant_id <> '00000000-0000-0000-0000-000000000000'");
                    table.ForeignKey(
                        name: "fk_ticketing_ticket_types_ticketing_performances_tenant_id_per",
                        columns: x => new { x.tenant_id, x.performance_id },
                        principalTable: "ticketing_performances",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_ticketing_events_tenant_id",
                table: "ticketing_events",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_ticketing_events_tenant_id_slug",
                table: "ticketing_events",
                columns: new[] { "tenant_id", "slug" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_ticketing_performances_tenant_id",
                table: "ticketing_performances",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_ticketing_performances_tenant_id_event_id",
                table: "ticketing_performances",
                columns: new[] { "tenant_id", "event_id" });

            migrationBuilder.CreateIndex(
                name: "ix_ticketing_ticket_types_tenant_id",
                table: "ticketing_ticket_types",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_ticketing_ticket_types_tenant_id_performance_id_name",
                table: "ticketing_ticket_types",
                columns: new[] { "tenant_id", "performance_id", "name" },
                unique: true);

            // Hand-written. "app.current_tenant_id" is set by TenantSessionInterceptor. No tenant means
            // NULL, which matches no row.
            migrationBuilder.Sql("""
                ALTER TABLE ticketing_events ENABLE ROW LEVEL SECURITY;
                ALTER TABLE ticketing_events FORCE ROW LEVEL SECURITY;
                CREATE POLICY ticketing_events_tenant_isolation
                ON ticketing_events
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

            migrationBuilder.Sql("""
                ALTER TABLE ticketing_performances ENABLE ROW LEVEL SECURITY;
                ALTER TABLE ticketing_performances FORCE ROW LEVEL SECURITY;
                CREATE POLICY ticketing_performances_tenant_isolation
                ON ticketing_performances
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

            migrationBuilder.Sql("""
                ALTER TABLE ticketing_ticket_types ENABLE ROW LEVEL SECURITY;
                ALTER TABLE ticketing_ticket_types FORCE ROW LEVEL SECURITY;
                CREATE POLICY ticketing_ticket_types_tenant_isolation
                ON ticketing_ticket_types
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
            // Dropping a table drops its policies too.
            migrationBuilder.DropTable(
                name: "ticketing_ticket_types");

            migrationBuilder.DropTable(
                name: "ticketing_performances");

            migrationBuilder.DropTable(
                name: "ticketing_events");
        }
    }
}
