// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFollowEdge : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "follow_edges",
                schema: "relationships",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    follower_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    followed_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    established_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_follow_edges", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_follow_edges_followed",
                schema: "relationships",
                table: "follow_edges",
                column: "followed_actor_id");

            migrationBuilder.CreateIndex(
                name: "uq_follow_edges_pair",
                schema: "relationships",
                table: "follow_edges",
                columns: new[] { "follower_actor_id", "followed_actor_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "follow_edges",
                schema: "relationships");
        }
    }
}
