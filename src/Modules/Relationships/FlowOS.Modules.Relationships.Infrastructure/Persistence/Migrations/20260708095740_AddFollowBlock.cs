// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFollowBlock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "follow_blocks",
                schema: "relationships",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    blocker_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    blocked_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    established_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_follow_blocks", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_follow_blocks_blocked",
                schema: "relationships",
                table: "follow_blocks",
                column: "blocked_actor_id");

            migrationBuilder.CreateIndex(
                name: "uq_follow_blocks_pair",
                schema: "relationships",
                table: "follow_blocks",
                columns: new[] { "blocker_actor_id", "blocked_actor_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "follow_blocks",
                schema: "relationships");
        }
    }
}
