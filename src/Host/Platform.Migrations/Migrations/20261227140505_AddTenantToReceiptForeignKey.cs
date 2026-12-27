using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Platform.Migrations
{
    /// <summary>
    /// Puts the tenant into the receipts' foreign key. PostgreSQL checks foreign keys without row-level
    /// security, so the old key on the message id alone accepted another tenant's message.
    /// </summary>
    public partial class AddTenantToReceiptForeignKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_outbox_handler_receipts_outbox_messages_message_id",
                table: "outbox_handler_receipts");

            migrationBuilder.AddUniqueConstraint(
                name: "ak_outbox_messages_tenant_id_id",
                table: "outbox_messages",
                columns: new[] { "tenant_id", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_outbox_handler_receipts_tenant_id_message_id",
                table: "outbox_handler_receipts",
                columns: new[] { "tenant_id", "message_id" });

            migrationBuilder.AddForeignKey(
                name: "fk_outbox_handler_receipts_outbox_messages_tenant_id_message_id",
                table: "outbox_handler_receipts",
                columns: new[] { "tenant_id", "message_id" },
                principalTable: "outbox_messages",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_outbox_handler_receipts_outbox_messages_tenant_id_message_id",
                table: "outbox_handler_receipts");

            migrationBuilder.DropUniqueConstraint(
                name: "ak_outbox_messages_tenant_id_id",
                table: "outbox_messages");

            migrationBuilder.DropIndex(
                name: "ix_outbox_handler_receipts_tenant_id_message_id",
                table: "outbox_handler_receipts");

            migrationBuilder.AddForeignKey(
                name: "fk_outbox_handler_receipts_outbox_messages_message_id",
                table: "outbox_handler_receipts",
                column: "message_id",
                principalTable: "outbox_messages",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
