// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261228100649_AddSharedMembershipMembers : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "allows_children",
            schema: "memberships",
            table: "memberships",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<int>(
            name: "seats",
            schema: "memberships",
            table: "memberships",
            type: "integer",
            nullable: false,
            defaultValue: 1);

        migrationBuilder.AddColumn<Guid>(
            name: "member_client_id",
            schema: "memberships",
            table: "membership_consumed_visits",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "membership_members",
            schema: "memberships",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                client_id = table.Column<Guid>(type: "uuid", nullable: false),
                is_child = table.Column<bool>(type: "boolean", nullable: false),
                added_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                membership_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_membership_members", x => x.id);
                table.ForeignKey(
                    name: "FK_membership_members_memberships_membership_id",
                    column: x => x.membership_id,
                    principalSchema: "memberships",
                    principalTable: "memberships",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_membership_members_client",
            schema: "memberships",
            table: "membership_members",
            column: "client_id");

        migrationBuilder.CreateIndex(
            name: "ux_membership_members_person",
            schema: "memberships",
            table: "membership_members",
            columns: new[] { "membership_id", "client_id" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "membership_members",
            schema: "memberships");

        migrationBuilder.DropColumn(
            name: "allows_children",
            schema: "memberships",
            table: "memberships");

        migrationBuilder.DropColumn(
            name: "seats",
            schema: "memberships",
            table: "memberships");

        migrationBuilder.DropColumn(
            name: "member_client_id",
            schema: "memberships",
            table: "membership_consumed_visits");
    }
}
