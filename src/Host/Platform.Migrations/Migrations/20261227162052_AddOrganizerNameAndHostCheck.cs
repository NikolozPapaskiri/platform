using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Platform.Migrations
{
    /// <summary>
    /// Gives organizers the name buyers see, and makes the database refuse a host that no request could
    /// match (the operator script adds hosts with SQL, past the application's own check).
    /// </summary>
    public partial class AddOrganizerNameAndHostCheck : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "name",
                table: "tenants",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            // Hand-written: organizers that already exist get their slug as a name, instead of the
            // generated default (an empty name, which the constraint below refuses).
            migrationBuilder.Sql("UPDATE tenants SET name = slug;");

            migrationBuilder.AlterColumn<string>(
                name: "name",
                table: "tenants",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200,
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_tenants_name_not_blank",
                table: "tenants",
                sql: "btrim(name) <> ''");

            migrationBuilder.AddCheckConstraint(
                name: "ck_tenants_slug_format",
                table: "tenants",
                sql: "slug COLLATE \"C\" ~ '^[a-z0-9]+(-[a-z0-9]+)*$'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_tenant_domains_host_normalized",
                table: "tenant_domains",
                sql: "host COLLATE \"C\" ~ '^(?!xn--)(?!.*\\.xn--)[a-z0-9]([a-z0-9.-]*[a-z0-9])?$'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_tenants_name_not_blank",
                table: "tenants");

            migrationBuilder.DropCheckConstraint(
                name: "ck_tenants_slug_format",
                table: "tenants");

            migrationBuilder.DropCheckConstraint(
                name: "ck_tenant_domains_host_normalized",
                table: "tenant_domains");

            migrationBuilder.DropColumn(
                name: "name",
                table: "tenants");
        }
    }
}
