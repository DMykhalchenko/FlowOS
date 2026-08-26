// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddScheduleSlotOwner : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // DEC-094 rule 1 (#4543). Every row that exists today is owned by the studio it belongs to —
            // that is the correct value, not a fallback, so it is WRITTEN rather than defaulted. EF's
            // generated version added both columns NOT NULL with defaults (Guid.Empty and ""), which would
            // have left every pre-existing class owned by nobody and made "unowned" a state the aggregate
            // forbids but the database contains. The three steps below are the whole point of this file:
            // add nullable, state the value, then close the door.
            foreach (var table in new[] { "schedule_slots", "recurring_schedules" })
            {
                migrationBuilder.AddColumn<Guid>(
                    name: "owner_id",
                    schema: "scheduling",
                    table: table,
                    type: "uuid",
                    nullable: true);

                migrationBuilder.AddColumn<string>(
                    name: "owner_kind",
                    schema: "scheduling",
                    table: table,
                    type: "character varying(32)",
                    maxLength: 32,
                    nullable: true);

                // The backfill, stated explicitly: the venue owned everything until hoteling.
                migrationBuilder.Sql(
                    $"UPDATE scheduling.{table} SET owner_id = tenant_id, owner_kind = 'Studio' WHERE owner_id IS NULL;");

                migrationBuilder.AlterColumn<Guid>(
                    name: "owner_id",
                    schema: "scheduling",
                    table: table,
                    type: "uuid",
                    nullable: false,
                    oldClrType: typeof(Guid),
                    oldType: "uuid",
                    oldNullable: true);

                migrationBuilder.AlterColumn<string>(
                    name: "owner_kind",
                    schema: "scheduling",
                    table: table,
                    type: "character varying(32)",
                    maxLength: 32,
                    nullable: false,
                    oldClrType: typeof(string),
                    oldType: "character varying(32)",
                    oldMaxLength: 32,
                    oldNullable: true);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "owner_id",
                schema: "scheduling",
                table: "schedule_slots");

            migrationBuilder.DropColumn(
                name: "owner_kind",
                schema: "scheduling",
                table: "schedule_slots");

            migrationBuilder.DropColumn(
                name: "owner_id",
                schema: "scheduling",
                table: "recurring_schedules");

            migrationBuilder.DropColumn(
                name: "owner_kind",
                schema: "scheduling",
                table: "recurring_schedules");
        }
    }
}
