// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// #3058 — rewrites every slot instant that was stored as local wall-time LABELLED UTC.
    ///
    /// The write path parsed the admin's input with <c>DateTimeStyles.AssumeUniversal</c>, so a typed
    /// "19:00" was stored as 19:00Z rather than the 16:00Z it means in summer Kyiv, and
    /// <c>RecurringSchedule.MaterialiseSlots</c> did the same to every occurrence of every series. The
    /// display path then called <c>ToLocalTime()</c>, a no-op on the UTC staging container — so the two
    /// errors cancelled exactly on screen and nothing looked wrong. They do NOT cancel on a developer
    /// machine in Kyiv: verified live, a row stored 05:02:53Z rendered as 08:02. The seeders write the same
    /// way, so seeded rows are in scope here too.
    ///
    /// <para><b>This migration IS the idempotency marker.</b> Once shifted, a corrected row is
    /// indistinguishable from a correctly-written one, so nothing in the DATA can say whether it has run —
    /// re-running would silently shift everything a second time. EF's migration history is the external
    /// record that makes running it exactly once structural rather than a matter of care.</para>
    ///
    /// <para>The offset is computed PER ROW by Postgres, never as a constant: <c>AT TIME ZONE</c> applies
    /// the rule in force on each row's own date, and Kyiv is +3 in summer and +2 in winter. Verified on
    /// both sides of the boundary before this was written — 2026-07-15 19:00Z to 16:00Z (3h) and
    /// 2026-01-15 19:00Z to 17:00Z (2h). Existing rows already span both.</para>
    ///
    /// <para>Generated with <c>dotnet ef</c> rather than written by hand, and that is not a style note: the
    /// first version was hand-written, had no <c>.Designer.cs</c>, compiled, committed, and silently never
    /// ran. That is precisely #2935 — the shape that left the Telegram bot dead in every environment for
    /// weeks. <c>EveryMigrationHasDesignerGuardTests</c> exists for exactly this and caught it.</para>
    ///
    /// <para><c>Down</c> is the exact inverse and is correct, but note what it cannot do: it restores the
    /// mislabelling, so it is only meaningful when rolling back the code that reads these values too.</para>
    /// </summary>
    public partial class CorrectSlotTimesMislabelledAsUtc : Migration
    {
        private const string Zone = "Europe/Kyiv";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Read the stored value as the wall clock it always was, then re-interpret it in the studio's
            // zone to get the true instant.
            migrationBuilder.Sql($"""
                UPDATE scheduling.schedule_slots
                SET start_utc = (start_utc AT TIME ZONE 'UTC') AT TIME ZONE '{Zone}',
                    end_utc   = (end_utc   AT TIME ZONE 'UTC') AT TIME ZONE '{Zone}';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql($"""
                UPDATE scheduling.schedule_slots
                SET start_utc = (start_utc AT TIME ZONE '{Zone}') AT TIME ZONE 'UTC',
                    end_utc   = (end_utc   AT TIME ZONE '{Zone}') AT TIME ZONE 'UTC';
                """);
        }
    }
}
