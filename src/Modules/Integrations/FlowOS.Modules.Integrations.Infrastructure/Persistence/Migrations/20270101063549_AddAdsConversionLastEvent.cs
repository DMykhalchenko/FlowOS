// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Integrations.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20270101063549_AddAdsConversionLastEvent : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "last_event_at",
            schema: "integrations",
            table: "teacher_ads_conversion_connections",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "last_event_at",
            schema: "integrations",
            table: "space_ads_conversion_connections",
            type: "timestamp with time zone",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "last_event_at",
            schema: "integrations",
            table: "teacher_ads_conversion_connections");

        migrationBuilder.DropColumn(
            name: "last_event_at",
            schema: "integrations",
            table: "space_ads_conversion_connections");
    }
}
