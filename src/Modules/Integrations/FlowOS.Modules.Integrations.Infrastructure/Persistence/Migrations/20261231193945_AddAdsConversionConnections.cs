// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Integrations.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261231193945_AddAdsConversionConnections : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "space_ads_conversion_connections",
            schema: "integrations",
            columns: table => new
            {
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                dataset_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                access_token_ref = table.Column<string>(type: "text", nullable: true),
                terms_version = table.Column<int>(type: "integer", nullable: false),
                terms_accepted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                terms_accepted_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_space_ads_conversion_connections", x => x.tenant_id);
            });

        migrationBuilder.CreateTable(
            name: "teacher_ads_conversion_connections",
            schema: "integrations",
            columns: table => new
            {
                actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                dataset_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                access_token_ref = table.Column<string>(type: "text", nullable: true),
                terms_version = table.Column<int>(type: "integer", nullable: false),
                terms_accepted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                terms_accepted_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_teacher_ads_conversion_connections", x => x.actor_id);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "space_ads_conversion_connections",
            schema: "integrations");

        migrationBuilder.DropTable(
            name: "teacher_ads_conversion_connections",
            schema: "integrations");
    }
}
