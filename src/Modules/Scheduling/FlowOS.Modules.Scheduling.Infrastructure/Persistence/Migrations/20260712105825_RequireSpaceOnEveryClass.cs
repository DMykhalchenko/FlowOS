// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RequireSpaceOnEveryClass : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // BACKFILL FIRST. EF's own AlterColumn would have filled every placeless row with
            // Guid.Empty — a reference to a space that does not exist, which is worse than the null it
            // replaces: null at least says "unknown", while an empty guid says "this one" and lies.
            //
            // A studio with no space gets one (the studio IS a space until its owner says otherwise —
            // the same default a new studio now receives at registration), and every placeless class
            // moves into its studio's first space. All of it stays inside the scheduling schema: a
            // migration that reaches into another module's tables puts a cross-module dependency into
            // the database itself, and on a fresh database those tables may not exist yet — which is
            // exactly how #2507's migration broke (42P01, and the app never started).
            migrationBuilder.Sql("""
                INSERT INTO scheduling.halls (id, tenant_id, name, capacity, equipment, photo_url, disciplines_welcomed)
                SELECT gen_random_uuid(), t.tenant_id, 'Простір студії', 20, NULL, NULL, '[]'::jsonb
                FROM (
                    SELECT DISTINCT tenant_id FROM scheduling.schedule_slots WHERE hall_id IS NULL
                    UNION
                    SELECT DISTINCT tenant_id FROM scheduling.recurring_schedules WHERE hall_id IS NULL
                ) t
                WHERE NOT EXISTS (SELECT 1 FROM scheduling.halls h WHERE h.tenant_id = t.tenant_id);

                UPDATE scheduling.schedule_slots s
                SET hall_id = (SELECT h.id FROM scheduling.halls h WHERE h.tenant_id = s.tenant_id ORDER BY h.name LIMIT 1)
                WHERE s.hall_id IS NULL;

                UPDATE scheduling.recurring_schedules r
                SET hall_id = (SELECT h.id FROM scheduling.halls h WHERE h.tenant_id = r.tenant_id ORDER BY h.name LIMIT 1)
                WHERE r.hall_id IS NULL;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "hall_id",
                schema: "scheduling",
                table: "schedule_slots",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "hall_id",
                schema: "scheduling",
                table: "recurring_schedules",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "hall_id",
                schema: "scheduling",
                table: "schedule_slots",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<Guid>(
                name: "hall_id",
                schema: "scheduling",
                table: "recurring_schedules",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");
        }
    }
}
