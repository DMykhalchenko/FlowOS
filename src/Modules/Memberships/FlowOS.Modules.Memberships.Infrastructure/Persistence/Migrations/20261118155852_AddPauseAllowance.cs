// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPauseAllowance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "pause_days_allowed",
                schema: "memberships",
                table: "memberships",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "pause_days_used",
                schema: "memberships",
                table: "memberships",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateOnly>(
                name: "paused_since",
                schema: "memberships",
                table: "memberships",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "pause_days_allowed",
                schema: "memberships",
                table: "membership_purchases",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "pause_days_allowed",
                schema: "memberships",
                table: "membership_plans",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "pause_days_allowed",
                schema: "memberships",
                table: "memberships");

            migrationBuilder.DropColumn(
                name: "pause_days_used",
                schema: "memberships",
                table: "memberships");

            migrationBuilder.DropColumn(
                name: "paused_since",
                schema: "memberships",
                table: "memberships");

            migrationBuilder.DropColumn(
                name: "pause_days_allowed",
                schema: "memberships",
                table: "membership_purchases");

            migrationBuilder.DropColumn(
                name: "pause_days_allowed",
                schema: "memberships",
                table: "membership_plans");
        }
    }
}
