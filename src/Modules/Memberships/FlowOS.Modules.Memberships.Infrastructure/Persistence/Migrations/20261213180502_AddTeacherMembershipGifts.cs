// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTeacherMembershipGifts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "teacher_membership_gifts",
                schema: "memberships",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(22)", maxLength: 22, nullable: false),
                    plan_id = table.Column<Guid>(type: "uuid", nullable: false),
                    plan_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    purchase_id = table.Column<Guid>(type: "uuid", nullable: false),
                    buyer_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recipient_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    wish = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    issued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    valid_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    confirmed_by_actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    activated_by_actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    activated_membership_id = table.Column<Guid>(type: "uuid", nullable: true),
                    activated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    expired_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    refunded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_teacher_membership_gifts", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_teacher_membership_gifts_actor_state",
                schema: "memberships",
                table: "teacher_membership_gifts",
                columns: new[] { "actor_id", "state" });

            migrationBuilder.CreateIndex(
                name: "ux_teacher_membership_gifts_code",
                schema: "memberships",
                table: "teacher_membership_gifts",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_teacher_membership_gifts_purchase",
                schema: "memberships",
                table: "teacher_membership_gifts",
                column: "purchase_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "teacher_membership_gifts",
                schema: "memberships");
        }
    }
}
