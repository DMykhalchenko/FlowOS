// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTeacherSeekRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "teacher_seek_requests",
                schema: "relationships",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    published_by_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    discipline = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    when_days = table.Column<int>(type: "integer", nullable: false),
                    when_parts = table.Column<int>(type: "integer", nullable: false),
                    format = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    arrangement = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    demand_count = table.Column<int>(type: "integer", nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_teacher_seek_requests", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "teacher_seek_responses",
                schema: "relationships",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    teacher_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_teacher_seek_responses", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_teacher_seek_requests_status_expires",
                schema: "relationships",
                table: "teacher_seek_requests",
                columns: new[] { "status", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ux_teacher_seek_requests_open_discipline",
                schema: "relationships",
                table: "teacher_seek_requests",
                columns: new[] { "tenant_id", "discipline" },
                unique: true,
                filter: "status = 'Open'");

            migrationBuilder.CreateIndex(
                name: "ix_teacher_seek_responses_teacher_kind",
                schema: "relationships",
                table: "teacher_seek_responses",
                columns: new[] { "teacher_actor_id", "kind" });

            migrationBuilder.CreateIndex(
                name: "ux_teacher_seek_responses_request_teacher",
                schema: "relationships",
                table: "teacher_seek_responses",
                columns: new[] { "request_id", "teacher_actor_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "teacher_seek_requests",
                schema: "relationships");

            migrationBuilder.DropTable(
                name: "teacher_seek_responses",
                schema: "relationships");
        }
    }
}
