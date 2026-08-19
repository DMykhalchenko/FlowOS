// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ConvergeStudioFollowOntoFollowEdge : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {

            migrationBuilder.DropIndex(
                name: "ix_follow_edges_followed",
                schema: "relationships",
                table: "follow_edges");

            migrationBuilder.DropIndex(
                name: "uq_follow_edges_pair",
                schema: "relationships",
                table: "follow_edges");

            migrationBuilder.RenameColumn(
                name: "followed_actor_id",
                schema: "relationships",
                table: "follow_edges",
                newName: "followed_id");

            migrationBuilder.AddColumn<int>(
                name: "followed_kind",
                schema: "relationships",
                table: "follow_edges",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "ix_follow_edges_followed",
                schema: "relationships",
                table: "follow_edges",
                columns: new[] { "followed_kind", "followed_id" });

            migrationBuilder.CreateIndex(
                name: "uq_follow_edges_pair",
                schema: "relationships",
                table: "follow_edges",
                columns: new[] { "follower_actor_id", "followed_kind", "followed_id" },
                unique: true);

            // #2650 (ADR-0016) — MOVE THE STUDIO LEG IN, THEN DROP THE TABLE. Order is the whole point: EF
            // generated the DropTable FIRST, which would have deleted every studio-follow before the columns
            // it moves into even existed. A migration that drops a table it has not read yet is a migration
            // that loses data silently, and no test would have noticed — the follows would simply be gone.
            migrationBuilder.Sql(@"
                INSERT INTO relationships.follow_edges (id, follower_actor_id, followed_kind, followed_id, established_at)
                SELECT gen_random_uuid(), student_actor_id, 1, studio_tenant_id, established_at
                FROM relationships.student_studio_edges
                ON CONFLICT DO NOTHING;");

            // The second aggregate is gone. It differed from FollowEdge in exactly one thing — WHAT it pointed
            // at — and that divergence is what let #2643 happen: the block filter was added to one projection
            // and its near-copy never got it. One table now, so one place left that can forget a rule.

            migrationBuilder.DropTable(
                name: "student_studio_edges",
                schema: "relationships");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_follow_edges_followed",
                schema: "relationships",
                table: "follow_edges");

            migrationBuilder.DropIndex(
                name: "uq_follow_edges_pair",
                schema: "relationships",
                table: "follow_edges");

            migrationBuilder.DropColumn(
                name: "followed_kind",
                schema: "relationships",
                table: "follow_edges");

            migrationBuilder.RenameColumn(
                name: "followed_id",
                schema: "relationships",
                table: "follow_edges",
                newName: "followed_actor_id");

            migrationBuilder.CreateTable(
                name: "student_studio_edges",
                schema: "relationships",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    established_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    student_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    studio_tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_student_studio_edges", x => x.id);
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

            migrationBuilder.CreateIndex(
                name: "ix_student_studio_edges_studio",
                schema: "relationships",
                table: "student_studio_edges",
                column: "studio_tenant_id");

            migrationBuilder.CreateIndex(
                name: "uq_student_studio_edges_pair",
                schema: "relationships",
                table: "student_studio_edges",
                columns: new[] { "student_actor_id", "studio_tenant_id" },
                unique: true);
        }
    }
}
