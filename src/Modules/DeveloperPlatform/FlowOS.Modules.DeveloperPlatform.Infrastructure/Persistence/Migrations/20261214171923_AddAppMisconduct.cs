// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.DeveloperPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAppMisconduct : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "held_at",
                schema: "developer_platform",
                table: "app_registrations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "app_misconduct_reports",
                schema: "developer_platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    app_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    filed_by_studio_id = table.Column<Guid>(type: "uuid", nullable: true),
                    category = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    filed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_app_misconduct_reports", x => x.id);
                    table.ForeignKey(
                        name: "FK_app_misconduct_reports_app_registrations_app_id",
                        column: x => x.app_id,
                        principalSchema: "developer_platform",
                        principalTable: "app_registrations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "app_misconduct_review_outcomes",
                schema: "developer_platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    app_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decision = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    report_ids = table.Column<List<Guid>>(type: "uuid[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_app_misconduct_review_outcomes", x => x.id);
                    table.ForeignKey(
                        name: "FK_app_misconduct_review_outcomes_app_registrations_app_id",
                        column: x => x.app_id,
                        principalSchema: "developer_platform",
                        principalTable: "app_registrations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "app_misconduct_responses",
                schema: "developer_platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    report_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    responded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_app_misconduct_responses", x => x.id);
                    table.ForeignKey(
                        name: "FK_app_misconduct_responses_app_misconduct_reports_report_id",
                        column: x => x.report_id,
                        principalSchema: "developer_platform",
                        principalTable: "app_misconduct_reports",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_app_misconduct_reports_app",
                schema: "developer_platform",
                table: "app_misconduct_reports",
                column: "app_id");

            migrationBuilder.CreateIndex(
                name: "ix_app_misconduct_responses_report",
                schema: "developer_platform",
                table: "app_misconduct_responses",
                column: "report_id");

            migrationBuilder.CreateIndex(
                name: "ix_app_misconduct_review_outcomes_app",
                schema: "developer_platform",
                table: "app_misconduct_review_outcomes",
                column: "app_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "app_misconduct_responses",
                schema: "developer_platform");

            migrationBuilder.DropTable(
                name: "app_misconduct_review_outcomes",
                schema: "developer_platform");

            migrationBuilder.DropTable(
                name: "app_misconduct_reports",
                schema: "developer_platform");

            migrationBuilder.DropColumn(
                name: "held_at",
                schema: "developer_platform",
                table: "app_registrations");
        }
    }
}
