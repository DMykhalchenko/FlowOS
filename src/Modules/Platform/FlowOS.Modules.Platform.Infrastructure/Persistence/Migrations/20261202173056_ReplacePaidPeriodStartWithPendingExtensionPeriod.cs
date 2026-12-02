// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReplacePaidPeriodStartWithPendingExtensionPeriod : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "paid_period_starts_at",
                schema: "platform",
                table: "subscriptions");

            migrationBuilder.AddColumn<int>(
                name: "pending_extension_period",
                schema: "platform",
                table: "subscriptions",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "pending_extension_period",
                schema: "platform",
                table: "subscriptions");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "paid_period_starts_at",
                schema: "platform",
                table: "subscriptions",
                type: "timestamp with time zone",
                nullable: true);
        }
    }
}
