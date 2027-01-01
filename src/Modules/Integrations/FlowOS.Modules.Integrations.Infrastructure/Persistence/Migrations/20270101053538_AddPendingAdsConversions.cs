// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Integrations.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20270101053538_AddPendingAdsConversions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "space_pending_ads_conversions",
            schema: "integrations",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                visitor_key = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                subject_id = table.Column<Guid>(type: "uuid", nullable: false),
                recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_space_pending_ads_conversions", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "teacher_pending_ads_conversions",
            schema: "integrations",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                visitor_key = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                subject_id = table.Column<Guid>(type: "uuid", nullable: false),
                recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_teacher_pending_ads_conversions", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_space_pending_ads_conversions_tenant_id_kind_subject_id",
            schema: "integrations",
            table: "space_pending_ads_conversions",
            columns: new[] { "tenant_id", "kind", "subject_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_space_pending_ads_conversions_tenant_id_visitor_key",
            schema: "integrations",
            table: "space_pending_ads_conversions",
            columns: new[] { "tenant_id", "visitor_key" });

        migrationBuilder.CreateIndex(
            name: "IX_teacher_pending_ads_conversions_actor_id_kind_subject_id",
            schema: "integrations",
            table: "teacher_pending_ads_conversions",
            columns: new[] { "actor_id", "kind", "subject_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_teacher_pending_ads_conversions_actor_id_visitor_key",
            schema: "integrations",
            table: "teacher_pending_ads_conversions",
            columns: new[] { "actor_id", "visitor_key" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "space_pending_ads_conversions",
            schema: "integrations");

        migrationBuilder.DropTable(
            name: "teacher_pending_ads_conversions",
            schema: "integrations");
    }
}
