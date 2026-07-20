using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// #3058 — rewrites every slot instant that was stored as local wall-time LABELLED UTC.
    ///
    /// The write path parsed the admin's input with <c>DateTimeStyles.AssumeUniversal</c>, so a typed
    /// "19:00" was stored as 19:00Z rather than the 16:00Z it means in summer Kyiv. The display path then
    /// called <c>ToLocalTime()</c>, which on the UTC staging container is a no-op — so the two errors
    /// cancelled exactly on screen and nothing looked wrong. (They do NOT cancel on a developer machine
    /// in Kyiv: verified live, a row stored 05:02:53Z rendered as 08:02.) The seeders write the same way,
    /// so seeded rows are in scope here too, not only admin-created ones.
    ///
    /// <para><b>This migration IS the idempotency marker.</b> Once shifted, a corrected row is
    /// indistinguishable from a correctly-written one, so nothing in the DATA can say whether it has run
    /// — re-running would silently shift everything a second time. EF's migration history is the external
    /// record that makes running it exactly once structural rather than a matter of care.</para>
    ///
    /// <para>The offset is computed PER ROW by Postgres, never as a constant: <c>AT TIME ZONE</c> applies
    /// the rule in force on each row's own date, and Kyiv is +3 in summer and +2 in winter. Verified on
    /// both sides of the boundary before this was written — 2026-07-15 19:00Z → 16:00Z (3h) and
    /// 2026-01-15 19:00Z → 17:00Z (2h). Existing rows already span both.</para>
    ///
    /// <para><c>Down</c> is the exact inverse and is correct, but note what it cannot do: it restores the
    /// mislabelling, so it is only meaningful when rolling back the code that reads these values too.</para>
    /// </summary>
    // These two attributes are what EF actually discovers a migration by; the generated `.Designer.cs`
    // normally carries them. Written by hand here because this migration changes DATA and not the model,
    // so there is no snapshot to regenerate — and omitting them is silent: the migration compiles, ships,
    // and simply never runs. Caught by reading the database back rather than by trusting the file existed.
    [DbContext(typeof(SchedulingDbContext))]
    [Migration("20260719213000_CorrectSlotTimesMislabelledAsUtc")]
    public partial class CorrectSlotTimesMislabelledAsUtc : Migration
    {
        private const string Zone = "Europe/Kyiv";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Read the stored value as the wall-clock it always was, then re-interpret it in the studio's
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
