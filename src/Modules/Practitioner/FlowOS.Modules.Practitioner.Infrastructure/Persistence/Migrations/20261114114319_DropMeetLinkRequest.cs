// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DropMeetLinkRequest : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // IF EXISTS on purpose: the table was created by an earlier migration of the same task that was never applied on every stand
            // (staging has no such table), and a plain DROP TABLE failed the host's start-up there in a restart loop (#10259).
            migrationBuilder.Sql("DROP TABLE IF EXISTS practitioner.meet_link_requests;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "meet_link_requests",
                schema: "practitioner",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    attempt_count = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_error = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    practitioner_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    state = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_meet_link_requests", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_meet_link_requests_state",
                schema: "practitioner",
                table: "meet_link_requests",
                column: "state");

            migrationBuilder.CreateIndex(
                name: "ix_meet_link_requests_tenant_session",
                schema: "practitioner",
                table: "meet_link_requests",
                columns: new[] { "tenant_id", "session_id" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);
        }
    }
}
