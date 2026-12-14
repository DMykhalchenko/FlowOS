// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TeacherGiftOrderClosing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "closed_at",
                schema: "memberships",
                table: "teacher_gift_orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "gift_id",
                schema: "memberships",
                table: "teacher_gift_orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "paid_with",
                schema: "memberships",
                table: "teacher_gift_orders",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "closed_at",
                schema: "memberships",
                table: "teacher_gift_orders");

            migrationBuilder.DropColumn(
                name: "gift_id",
                schema: "memberships",
                table: "teacher_gift_orders");

            migrationBuilder.DropColumn(
                name: "paid_with",
                schema: "memberships",
                table: "teacher_gift_orders");
        }
    }
}
