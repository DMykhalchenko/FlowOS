// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Payments.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderAttemptLapsedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "attempt_lapsed_at",
                schema: "payments",
                table: "orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_orders_unattempted_created_at",
                schema: "payments",
                table: "orders",
                column: "created_at",
                filter: "voided_at IS NULL AND attempt_lapsed_at IS NULL AND amount_due_kopecks > 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_orders_unattempted_created_at",
                schema: "payments",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "attempt_lapsed_at",
                schema: "payments",
                table: "orders");
        }
    }
}
