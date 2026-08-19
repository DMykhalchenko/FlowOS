// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMembershipPurchasedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // #3744 — three steps, and the second one is the point of the migration.
            //
            // EF's generated default for a non-nullable DateTimeOffset is 0001-01-01. Left alone, every
            // membership that already exists would carry it — and since PurchasedAt is now the tie-break
            // for which membership a visit is drawn from, ALL pre-existing rows would sort equal and first,
            // which is the arbitrary Guid ordering this change exists to remove, wearing a timestamp.
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "purchased_at",
                schema: "memberships",
                table: "memberships",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            // Backfill from valid_from — a PROXY, not a measurement (owner ruling, #3744). The real
            // purchase moment of an existing row is unrecoverable, and valid_from is the only column that
            // correlates with it. It is a day LABEL a human typed, so a back-dated membership will sort as
            // though acquired earlier than one genuinely bought before it. Accepted deliberately: it is
            // wrong only for back-dated rows, whereas 0001-01-01 is wrong for every row.
            migrationBuilder.Sql(
                "UPDATE memberships.memberships SET purchased_at = valid_from;");

            // Drop the column default so a future INSERT cannot silently acquire 0001-01-01 by omitting the
            // value. The EF model declares no default (see MembershipsDbContext), so keeping one here would
            // also leave the database and the model disagreeing.
            migrationBuilder.Sql(
                "ALTER TABLE memberships.memberships ALTER COLUMN purchased_at DROP DEFAULT;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "purchased_at",
                schema: "memberships",
                table: "memberships");
        }
    }
}
