// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AddPlatformCountdownPreference : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "platform_countdown_preferences",
            schema: "notifications",
            columns: table => new
            {
                actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                threshold_minutes = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_platform_countdown_preferences", x => x.actor_id);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "platform_countdown_preferences",
            schema: "notifications");
    }
}
