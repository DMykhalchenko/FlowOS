// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PlanScopeReplacesCoversIndividual : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "scope",
                schema: "memberships",
                table: "memberships",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            // Group (1) for every row; Individual (2) added where the old flag was set (DEC-241).
            migrationBuilder.Sql("UPDATE memberships.memberships SET scope = 1 | CASE WHEN covers_individual_sessions THEN 2 ELSE 0 END;");

            migrationBuilder.DropColumn(
                name: "covers_individual_sessions",
                schema: "memberships",
                table: "memberships");

            migrationBuilder.AddColumn<int>(
                name: "scope",
                schema: "memberships",
                table: "membership_purchases",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            // Group (1) for every row; Individual (2) added where the old flag was set (DEC-241).
            migrationBuilder.Sql("UPDATE memberships.membership_purchases SET scope = 1 | CASE WHEN covers_individual_sessions THEN 2 ELSE 0 END;");

            migrationBuilder.DropColumn(
                name: "covers_individual_sessions",
                schema: "memberships",
                table: "membership_purchases");

            migrationBuilder.AddColumn<int>(
                name: "scope",
                schema: "memberships",
                table: "membership_plans",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            // Group (1) for every row; Individual (2) added where the old flag was set (DEC-241).
            migrationBuilder.Sql("UPDATE memberships.membership_plans SET scope = 1 | CASE WHEN covers_individual_sessions THEN 2 ELSE 0 END;");

            migrationBuilder.DropColumn(
                name: "covers_individual_sessions",
                schema: "memberships",
                table: "membership_plans");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "covers_individual_sessions",
                schema: "memberships",
                table: "memberships",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("UPDATE memberships.memberships SET covers_individual_sessions = (scope & 2) <> 0;");

            migrationBuilder.DropColumn(
                name: "scope",
                schema: "memberships",
                table: "memberships");

            migrationBuilder.AddColumn<bool>(
                name: "covers_individual_sessions",
                schema: "memberships",
                table: "membership_purchases",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("UPDATE memberships.membership_purchases SET covers_individual_sessions = (scope & 2) <> 0;");

            migrationBuilder.DropColumn(
                name: "scope",
                schema: "memberships",
                table: "membership_purchases");

            migrationBuilder.AddColumn<bool>(
                name: "covers_individual_sessions",
                schema: "memberships",
                table: "membership_plans",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("UPDATE memberships.membership_plans SET covers_individual_sessions = (scope & 2) <> 0;");

            migrationBuilder.DropColumn(
                name: "scope",
                schema: "memberships",
                table: "membership_plans");
        }
    }
}
