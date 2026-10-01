// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCoversIndividualSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "covers_individual_sessions",
                schema: "memberships",
                table: "memberships",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "covers_individual_sessions",
                schema: "memberships",
                table: "membership_purchases",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "covers_individual_sessions",
                schema: "memberships",
                table: "membership_plans",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "covers_individual_sessions",
                schema: "memberships",
                table: "memberships");

            migrationBuilder.DropColumn(
                name: "covers_individual_sessions",
                schema: "memberships",
                table: "membership_purchases");

            migrationBuilder.DropColumn(
                name: "covers_individual_sessions",
                schema: "memberships",
                table: "membership_plans");
        }
    }
}
