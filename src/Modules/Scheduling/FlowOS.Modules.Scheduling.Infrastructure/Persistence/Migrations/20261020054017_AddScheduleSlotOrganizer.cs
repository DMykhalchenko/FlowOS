// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddScheduleSlotOrganizer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // DEC-249 item 6 (#7421). Every row that exists today is organised by its own owner — a studio
            // organises its own space, a practitioner organises personally — so that value is WRITTEN, not
            // defaulted. EF's generated version added both columns NOT NULL with Guid.Empty/"" defaults, which
            // would make every pre-existing slot's organiser the "unassigned" state the aggregate forbids. The
            // three steps below (add nullable, state the value, close the door) mirror AddScheduleSlotOwner and
            // are the whole point of hand-writing this file. No foreign-hosted slot can exist yet (HostStudio
            // is refused until the SlotHostingRequest task), so the owner → organiser mapping is exhaustive.
            // The CASE below covers every SlotOwnerKind (Studio, Practitioner); if a third kind is ever added,
            // EXTEND THIS CASE — an unmapped owner_kind leaves organizer_kind NULL and the NOT NULL alter that
            // follows then fails on migrate rather than silently storing a bad value.
            migrationBuilder.AddColumn<Guid>(
                name: "organizer_id",
                schema: "scheduling",
                table: "schedule_slots",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "organizer_kind",
                schema: "scheduling",
                table: "schedule_slots",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.Sql(
                "UPDATE scheduling.schedule_slots " +
                "SET organizer_id = owner_id, " +
                "organizer_kind = CASE owner_kind WHEN 'Studio' THEN 'OwnSpace' WHEN 'Practitioner' THEN 'Self' END " +
                "WHERE organizer_kind IS NULL;");

            migrationBuilder.AlterColumn<Guid>(
                name: "organizer_id",
                schema: "scheduling",
                table: "schedule_slots",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "organizer_kind",
                schema: "scheduling",
                table: "schedule_slots",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32,
                oldNullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "organizer_id",
                schema: "scheduling",
                table: "schedule_slots");

            migrationBuilder.DropColumn(
                name: "organizer_kind",
                schema: "scheduling",
                table: "schedule_slots");
        }
    }
}
