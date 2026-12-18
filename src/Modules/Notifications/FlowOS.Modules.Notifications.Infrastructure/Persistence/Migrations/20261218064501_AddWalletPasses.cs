// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWalletPasses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "wallet_passes",
                schema: "notifications",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    booking_ref = table.Column<Guid>(type: "uuid", nullable: false),
                    serial = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    auth_token = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    changed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wallet_passes", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wallet_pass_devices",
                schema: "notifications",
                columns: table => new
                {
                    device_library_id = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    pass_id = table.Column<Guid>(type: "uuid", nullable: false),
                    push_token = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    registered_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wallet_pass_devices", x => new { x.pass_id, x.device_library_id });
                    table.ForeignKey(
                        name: "FK_wallet_pass_devices_wallet_passes_pass_id",
                        column: x => x.pass_id,
                        principalSchema: "notifications",
                        principalTable: "wallet_passes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ux_wallet_passes_booking",
                schema: "notifications",
                table: "wallet_passes",
                column: "booking_ref",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_wallet_passes_serial",
                schema: "notifications",
                table: "wallet_passes",
                column: "serial",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "wallet_pass_devices",
                schema: "notifications");

            migrationBuilder.DropTable(
                name: "wallet_passes",
                schema: "notifications");
        }
    }
}
