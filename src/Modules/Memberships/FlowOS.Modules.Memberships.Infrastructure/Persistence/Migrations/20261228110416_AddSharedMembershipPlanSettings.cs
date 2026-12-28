// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261228110416_AddSharedMembershipPlanSettings : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "allows_children",
            schema: "memberships",
            table: "membership_purchases",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<int>(
            name: "seats",
            schema: "memberships",
            table: "membership_purchases",
            type: "integer",
            nullable: false,
            defaultValue: 1);

        migrationBuilder.AddColumn<bool>(
            name: "allows_children",
            schema: "memberships",
            table: "membership_plans",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<int>(
            name: "seats",
            schema: "memberships",
            table: "membership_plans",
            type: "integer",
            nullable: false,
            defaultValue: 1);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "allows_children",
            schema: "memberships",
            table: "membership_purchases");

        migrationBuilder.DropColumn(
            name: "seats",
            schema: "memberships",
            table: "membership_purchases");

        migrationBuilder.DropColumn(
            name: "allows_children",
            schema: "memberships",
            table: "membership_plans");

        migrationBuilder.DropColumn(
            name: "seats",
            schema: "memberships",
            table: "membership_plans");
    }
}
