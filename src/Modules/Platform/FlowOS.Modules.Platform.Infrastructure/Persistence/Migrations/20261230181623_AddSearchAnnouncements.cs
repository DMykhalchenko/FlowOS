// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261230181623_AddSearchAnnouncements : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "search_announcements",
            schema: "platform",
            columns: table => new
            {
                path = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                content_modified_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                announced_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_search_announcements", x => x.path);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "search_announcements",
            schema: "platform");
    }
}
