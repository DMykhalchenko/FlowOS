// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFirstVisitTermStart : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "term_start_latest_on",
                schema: "memberships",
                table: "memberships",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "first_visit_start_within_days",
                schema: "memberships",
                table: "membership_purchases",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "first_visit_start_within_days",
                schema: "memberships",
                table: "membership_plans",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "term_start_latest_on",
                schema: "memberships",
                table: "memberships");

            migrationBuilder.DropColumn(
                name: "first_visit_start_within_days",
                schema: "memberships",
                table: "membership_purchases");

            migrationBuilder.DropColumn(
                name: "first_visit_start_within_days",
                schema: "memberships",
                table: "membership_plans");
        }
    }
}
