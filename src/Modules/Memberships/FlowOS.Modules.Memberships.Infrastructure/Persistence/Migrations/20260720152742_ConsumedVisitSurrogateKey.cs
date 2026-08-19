// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ConsumedVisitSurrogateKey : Migration
    {
        /// <inheritdoc />
        /// <remarks>
        /// #3114. The added column takes Guid.Empty as its default for pre-existing rows, which would
        /// normally be a primary-key collision waiting to happen — every existing row would receive the
        /// same key. It is safe here for the one reason this migration exists: the table has never held a
        /// row. The insert path was classified Modified rather than Added and emitted no SQL at all, so
        /// nothing has ever written to this table since it was created (#3093). Checked directly on dev
        /// (0 rows, and 0 again after a successful consumption); staging and prod were not inspected, but
        /// they run the same code, which has no path that inserts.
        /// </remarks>
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_membership_consumed_visits",
                schema: "memberships",
                table: "membership_consumed_visits");

            migrationBuilder.AddColumn<Guid>(
                name: "id",
                schema: "memberships",
                table: "membership_consumed_visits",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddPrimaryKey(
                name: "PK_membership_consumed_visits",
                schema: "memberships",
                table: "membership_consumed_visits",
                column: "id");

            migrationBuilder.CreateIndex(
                name: "IX_membership_consumed_visits_membership_id",
                schema: "memberships",
                table: "membership_consumed_visits",
                column: "membership_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_membership_consumed_visits",
                schema: "memberships",
                table: "membership_consumed_visits");

            migrationBuilder.DropIndex(
                name: "IX_membership_consumed_visits_membership_id",
                schema: "memberships",
                table: "membership_consumed_visits");

            migrationBuilder.DropColumn(
                name: "id",
                schema: "memberships",
                table: "membership_consumed_visits");

            migrationBuilder.AddPrimaryKey(
                name: "PK_membership_consumed_visits",
                schema: "memberships",
                table: "membership_consumed_visits",
                columns: new[] { "membership_id", "attendance_id" });
        }
    }
}
