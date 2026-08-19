// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTrustEntryRoleAndEdgeKind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "act_role",
                schema: "practitioner",
                table: "trust_ledger_entries",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "edge_kind",
                schema: "practitioner",
                table: "trust_ledger_entries",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "act_role",
                schema: "practitioner",
                table: "trust_ledger_entries");

            migrationBuilder.DropColumn(
                name: "edge_kind",
                schema: "practitioner",
                table: "trust_ledger_entries");
        }
    }
}
