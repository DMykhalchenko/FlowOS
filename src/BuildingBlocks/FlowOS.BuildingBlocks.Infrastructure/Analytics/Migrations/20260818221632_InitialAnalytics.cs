// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.BuildingBlocks.Infrastructure.Analytics.Migrations
{
    /// <inheritdoc />
    public partial class InitialAnalytics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "analytics");

            migrationBuilder.CreateTable(
                name: "cursor",
                schema: "analytics",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    last_processed_sequence = table.Column<long>(type: "bigint", nullable: false),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cursor", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "event_rollup",
                schema: "analytics",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    event_type = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    bucket_start_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    count = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_event_rollup", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "payment_funnel_rollup",
                schema: "analytics",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    provider = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    outcome = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    bucket_start_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    count = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payment_funnel_rollup", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "uq_event_rollup_tenant_event_bucket",
                schema: "analytics",
                table: "event_rollup",
                columns: new[] { "tenant_id", "event_type", "bucket_start_utc" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "uq_payment_funnel_rollup_tenant_provider_outcome_bucket",
                schema: "analytics",
                table: "payment_funnel_rollup",
                columns: new[] { "tenant_id", "provider", "outcome", "bucket_start_utc" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cursor",
                schema: "analytics");

            migrationBuilder.DropTable(
                name: "event_rollup",
                schema: "analytics");

            migrationBuilder.DropTable(
                name: "payment_funnel_rollup",
                schema: "analytics");
        }
    }
}
