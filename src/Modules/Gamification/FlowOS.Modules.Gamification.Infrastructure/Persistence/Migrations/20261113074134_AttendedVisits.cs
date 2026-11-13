// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Gamification.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AttendedVisits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ADR-0029: `xmin` is the PostgreSQL system column every table already has, so the scaffolded `xmin` column is left out of
            // CreateTable (the model snapshot still carries the row version).
            migrationBuilder.CreateTable(
                name: "attended_visits",
                schema: "gamification",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    owner_kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    subject_kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    subject_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurrence_id = table.Column<Guid>(type: "uuid", nullable: false),
                    attended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    source = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    voided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_attended_visits", x => x.id);
                    table.CheckConstraint("ck_attended_visits_tenant_matches_owner", "(owner_kind = 'Studio' AND tenant_id IS NOT NULL AND tenant_id = owner_id) OR (owner_kind = 'Practitioner' AND tenant_id IS NULL)");
                    table.CheckConstraint("ck_attended_visits_tenant_matches_subject", "(subject_kind = 'Client' AND tenant_id IS NOT NULL) OR (subject_kind = 'PlatformActor' AND tenant_id IS NULL)");
                });

            migrationBuilder.CreateIndex(
                name: "ix_attended_visits_occurrence",
                schema: "gamification",
                table: "attended_visits",
                column: "occurrence_id");

            migrationBuilder.CreateIndex(
                name: "ix_attended_visits_owner_subject_attended",
                schema: "gamification",
                table: "attended_visits",
                columns: new[] { "owner_kind", "owner_id", "subject_kind", "subject_id", "attended_at" });

            migrationBuilder.CreateIndex(
                name: "uq_attended_visits_tenant_subject_source",
                schema: "gamification",
                table: "attended_visits",
                columns: new[] { "tenant_id", "subject_kind", "subject_id", "source" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "attended_visits",
                schema: "gamification");
        }
    }
}
