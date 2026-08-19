// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPractitionerPlatformSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "practitioner");

            migrationBuilder.CreateTable(
                name: "practitioner_profiles",
                schema: "practitioner",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    display_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    disciplines = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_practitioner_profiles", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "studio_collaborations",
                schema: "practitioner",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    practitioner_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    practitioner_profile_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    poruka_granted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_studio_collaborations", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "trust_ledgers",
                schema: "practitioner",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    current_milestone = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trust_ledgers", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "trust_ledger_entries",
                schema: "practitioner",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    act_type = table.Column<int>(type: "integer", nullable: false),
                    base_delta = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    multiplier = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    participant_actor_ids = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    signaller_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    trust_ledger_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trust_ledger_entries", x => x.id);
                    table.ForeignKey(
                        name: "FK_trust_ledger_entries_trust_ledgers_trust_ledger_id",
                        column: x => x.trust_ledger_id,
                        principalSchema: "practitioner",
                        principalTable: "trust_ledgers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_practitioner_profiles_actor_id",
                schema: "practitioner",
                table: "practitioner_profiles",
                column: "actor_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_studio_collaborations_tenant_actor",
                schema: "practitioner",
                table: "studio_collaborations",
                columns: new[] { "tenant_id", "practitioner_actor_id" });

            migrationBuilder.CreateIndex(
                name: "ix_studio_collaborations_tenant_id",
                schema: "practitioner",
                table: "studio_collaborations",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "IX_trust_ledger_entries_trust_ledger_id",
                schema: "practitioner",
                table: "trust_ledger_entries",
                column: "trust_ledger_id");

            migrationBuilder.CreateIndex(
                name: "ix_trust_ledgers_actor_id",
                schema: "practitioner",
                table: "trust_ledgers",
                column: "actor_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "practitioner_profiles",
                schema: "practitioner");

            migrationBuilder.DropTable(
                name: "studio_collaborations",
                schema: "practitioner");

            migrationBuilder.DropTable(
                name: "trust_ledger_entries",
                schema: "practitioner");

            migrationBuilder.DropTable(
                name: "trust_ledgers",
                schema: "practitioner");
        }
    }
}
