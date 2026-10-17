// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddHallCreatedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "created_at_utc",
                schema: "scheduling",
                table: "halls",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            // Halls that existed before carry the time of their HallCreated fact where the log still has it; the rest keep the shared
            // earliest instant of the column default, so they rank equal and oldest and fall back to name, then id. Guarded: the log
            // table belongs to the shared outbox schema and a database migrated in isolation may not have it yet.
            migrationBuilder.Sql(@"
                DO $$
                BEGIN
                    IF to_regclass('flowos.outbox_messages') IS NOT NULL THEN
                        UPDATE scheduling.halls h
                        SET created_at_utc = m.occurred_at_utc
                        FROM flowos.outbox_messages m
                        WHERE m.event_type LIKE '%Scheduling.Domain.Events.HallCreated'
                          AND (m.payload::jsonb -> 'HallId' ->> 'Value')::uuid = h.id;
                    END IF;
                END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "created_at_utc",
                schema: "scheduling",
                table: "halls");
        }
    }
}
