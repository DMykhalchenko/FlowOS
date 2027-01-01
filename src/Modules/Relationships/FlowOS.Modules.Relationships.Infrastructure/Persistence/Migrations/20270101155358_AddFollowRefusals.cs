// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20270101155358_AddFollowRefusals : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "follow_refusals",
            schema: "relationships",
            columns: table => new
            {
                follower_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                followed_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                refused_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_follow_refusals", x => new { x.follower_actor_id, x.followed_actor_id });
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "follow_refusals",
            schema: "relationships");
    }
}
