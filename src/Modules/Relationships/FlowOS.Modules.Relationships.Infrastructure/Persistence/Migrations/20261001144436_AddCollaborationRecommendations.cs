// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCollaborationRecommendations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "collaboration_recommendations",
                schema: "relationships",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    recommender_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    direction = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    practitioner_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    studio_id = table.Column<Guid>(type: "uuid", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    recommended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                    // The scaffolded `xmin = table.Column<uint>(type: "xid", rowVersion: true …)` line was REMOVED:
                    // xmin is PostgreSQL's own SYSTEM column, present on every table, and listing it fails with
                    // "column name 'xmin' conflicts with a system column name". The model still maps the row
                    // version to it (#6776; same precedent as AddDataExportPackage and AddSessionInterestRequestConcurrencyToken).
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_collaboration_recommendations", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_collaboration_recommendations_open_pair",
                schema: "relationships",
                table: "collaboration_recommendations",
                columns: new[] { "studio_id", "practitioner_actor_id" },
                filter: "status = 'Open'");

            migrationBuilder.CreateIndex(
                name: "ix_collaboration_recommendations_recommender",
                schema: "relationships",
                table: "collaboration_recommendations",
                column: "recommender_actor_id");

            migrationBuilder.CreateIndex(
                name: "ux_collaboration_recommendations_open_or_dismissed",
                schema: "relationships",
                table: "collaboration_recommendations",
                columns: new[] { "recommender_actor_id", "direction", "studio_id", "practitioner_actor_id" },
                unique: true,
                filter: "status IN ('Open', 'Dismissed')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "collaboration_recommendations",
                schema: "relationships");
        }
    }
}
