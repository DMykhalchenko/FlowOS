// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddContactRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "contact_requests",
                schema: "relationships",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    student_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    asker_kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    asker_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_by_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    answered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                    // The scaffolded `xmin = table.Column<uint>(type: "xid", rowVersion: true …)` line was REMOVED: xmin is PostgreSQL's own SYSTEM column, present on every table, and listing it fails with "column name 'xmin' conflicts
                    // with a system column name". The model still maps the row version to it (same precedent as AddCollaborationRecommendations).
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_contact_requests", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_contact_requests_declined_pair",
                schema: "relationships",
                table: "contact_requests",
                columns: new[] { "asker_kind", "asker_id", "student_actor_id", "answered_at" },
                filter: "status = 'Declined'");

            migrationBuilder.CreateIndex(
                name: "ix_contact_requests_requested_by",
                schema: "relationships",
                table: "contact_requests",
                column: "requested_by_actor_id");

            migrationBuilder.CreateIndex(
                name: "ix_contact_requests_student",
                schema: "relationships",
                table: "contact_requests",
                column: "student_actor_id");

            migrationBuilder.CreateIndex(
                name: "ux_contact_requests_open_pair",
                schema: "relationships",
                table: "contact_requests",
                columns: new[] { "asker_kind", "asker_id", "student_actor_id" },
                unique: true,
                filter: "status = 'Open'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "contact_requests",
                schema: "relationships");
        }
    }
}
