// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Leasing.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddHallSeekRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "hall_seek_requests",
                schema: "leasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    teacher_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    when_days = table.Column<int>(type: "integer", nullable: false),
                    when_parts = table.Column<int>(type: "integer", nullable: false),
                    when_time = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    city_slug = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    district_slug = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    duration_minutes = table.Column<int>(type: "integer", nullable: false),
                    arrangement = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    max_hour_price_kopecks = table.Column<long>(type: "bigint", nullable: true),
                    people = table.Column<int>(type: "integer", nullable: false),
                    discipline = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    needs = table.Column<List<string>>(type: "text[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_hall_seek_requests", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_hall_seek_requests_status_city",
                schema: "leasing",
                table: "hall_seek_requests",
                columns: new[] { "status", "city_slug" });

            migrationBuilder.CreateIndex(
                name: "ix_hall_seek_requests_status_expires",
                schema: "leasing",
                table: "hall_seek_requests",
                columns: new[] { "status", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ux_hall_seek_requests_open_teacher",
                schema: "leasing",
                table: "hall_seek_requests",
                column: "teacher_actor_id",
                unique: true,
                filter: "status = 'Open'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "hall_seek_requests",
                schema: "leasing");
        }
    }
}
