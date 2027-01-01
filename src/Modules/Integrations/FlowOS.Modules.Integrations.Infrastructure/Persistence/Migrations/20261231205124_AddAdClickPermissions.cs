// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Integrations.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261231205124_AddAdClickPermissions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "space_ad_click_permissions",
            schema: "integrations",
            columns: table => new
            {
                visitor_key = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                click_mark = table.Column<string>(type: "character varying(1032)", maxLength: 1032, nullable: false),
                user_agent = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                given_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_space_ad_click_permissions", x => new { x.tenant_id, x.visitor_key });
            });

        migrationBuilder.CreateTable(
            name: "teacher_ad_click_permissions",
            schema: "integrations",
            columns: table => new
            {
                visitor_key = table.Column<Guid>(type: "uuid", nullable: false),
                actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                click_mark = table.Column<string>(type: "character varying(1032)", maxLength: 1032, nullable: false),
                user_agent = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                given_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_teacher_ad_click_permissions", x => new { x.actor_id, x.visitor_key });
            });

        migrationBuilder.CreateIndex(
            name: "IX_space_ad_click_permissions_expires_at",
            schema: "integrations",
            table: "space_ad_click_permissions",
            column: "expires_at");

        migrationBuilder.CreateIndex(
            name: "IX_teacher_ad_click_permissions_expires_at",
            schema: "integrations",
            table: "teacher_ad_click_permissions",
            column: "expires_at");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "space_ad_click_permissions",
            schema: "integrations");

        migrationBuilder.DropTable(
            name: "teacher_ad_click_permissions",
            schema: "integrations");
    }
}
