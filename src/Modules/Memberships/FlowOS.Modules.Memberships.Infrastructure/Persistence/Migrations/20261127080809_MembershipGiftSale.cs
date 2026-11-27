// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MembershipGiftSale : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "gift_buyer_actor_id",
                schema: "memberships",
                table: "membership_purchases",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "gift_id",
                schema: "memberships",
                table: "membership_purchases",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "gift_recipient_name",
                schema: "memberships",
                table: "membership_purchases",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "gift_valid_months",
                schema: "memberships",
                table: "membership_purchases",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "gift_wish",
                schema: "memberships",
                table: "membership_purchases",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "membership_gifts",
                schema: "memberships",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(22)", maxLength: 22, nullable: false),
                    plan_id = table.Column<Guid>(type: "uuid", nullable: false),
                    plan_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    purchase_id = table.Column<Guid>(type: "uuid", nullable: false),
                    buyer_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recipient_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    wish = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    issued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    valid_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    activated_by_actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    activated_membership_id = table.Column<Guid>(type: "uuid", nullable: true),
                    activated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    expired_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    refunded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_membership_gifts", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_membership_gifts_code",
                schema: "memberships",
                table: "membership_gifts",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_membership_gifts_purchase",
                schema: "memberships",
                table: "membership_gifts",
                column: "purchase_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "membership_gifts",
                schema: "memberships");

            migrationBuilder.DropColumn(
                name: "gift_buyer_actor_id",
                schema: "memberships",
                table: "membership_purchases");

            migrationBuilder.DropColumn(
                name: "gift_id",
                schema: "memberships",
                table: "membership_purchases");

            migrationBuilder.DropColumn(
                name: "gift_recipient_name",
                schema: "memberships",
                table: "membership_purchases");

            migrationBuilder.DropColumn(
                name: "gift_valid_months",
                schema: "memberships",
                table: "membership_purchases");

            migrationBuilder.DropColumn(
                name: "gift_wish",
                schema: "memberships",
                table: "membership_purchases");
        }
    }
}
