// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSessionInterestRequest : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "session_interest_requests",
                schema: "relationships",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    student_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    practitioner_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    window_starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    studio_hint_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_session_interest_requests", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_session_interest_requests_practitioner_status",
                schema: "relationships",
                table: "session_interest_requests",
                columns: new[] { "practitioner_actor_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ux_session_interest_requests_open_window",
                schema: "relationships",
                table: "session_interest_requests",
                columns: new[] { "student_actor_id", "practitioner_actor_id", "window_starts_at" },
                unique: true,
                filter: "status = 'Open'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "session_interest_requests",
                schema: "relationships");
        }
    }
}
