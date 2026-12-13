// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTeacherGiftOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "teacher_gift_orders",
                schema: "memberships",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    buyer_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    plan_id = table.Column<Guid>(type: "uuid", nullable: false),
                    plan_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    visit_count = table.Column<int>(type: "integer", nullable: false),
                    is_unlimited = table.Column<bool>(type: "boolean", nullable: false),
                    validity_days = table.Column<int>(type: "integer", nullable: false),
                    scope = table.Column<int>(type: "integer", nullable: false),
                    price_kopecks = table.Column<long>(type: "bigint", nullable: false),
                    valid_months = table.Column<int>(type: "integer", nullable: false),
                    recipient_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    wish = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ordered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_teacher_gift_orders", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_teacher_gift_orders_actor_status",
                schema: "memberships",
                table: "teacher_gift_orders",
                columns: new[] { "actor_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_teacher_gift_orders_buyer",
                schema: "memberships",
                table: "teacher_gift_orders",
                column: "buyer_actor_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "teacher_gift_orders",
                schema: "memberships");
        }
    }
}
