using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Memberships.Domain;

/// <summary>
/// #3114 — the consumed-visit record must actually be WRITTEN.
///
/// <para>The double-spend guard built by #3093/#3099 was inert for its whole life: table, migration,
/// unique index and mapping were all correct, and not one row was ever inserted. The cause was a change-
/// tracker classification, not a broken query — a new <c>ConsumedVisit</c> arrived with its
/// caller-supplied composite key already populated, so EF classified it <c>Modified</c> rather than
/// <c>Added</c>; every property it had was part of that key, so the "update" had no column to write and
/// EF emitted <b>no SQL at all</b>. No exception, no failed statement, nothing in the Postgres log.</para>
///
/// <para><b>Why these tests are here and not in the container suite.</b> The bug is reproducible without a
/// database, because the state EF assigns is decided by the change tracker, not by the provider. That is
/// the whole argument: this asserts an EF classification, and an EF classification needs no store.</para>
///
/// <para>#3118 — <b>the argument that originally shipped here was that "RequiresContainer runs in no gate
/// (`fast`/`ci` both exclude it)". That is false</b>, and it is corrected rather than quietly deleted
/// because a wrong premise left in a merged commit is what the next person inherits. `dev.ps1` adds
/// `Category!=RequiresContainer` <b>only when Podman is unavailable</b> (see its test-filter selection,
/// guarded by `Get-ContainerRuntime`); CI nodes have Podman and therefore DO run the container suite —
/// FlowOS#3109's CI run executed `FlowOS.Tests.Integration.Migrations.dll` in full. The placement is
/// still right, but it stands on what the test NEEDS, not on a gate that does not exist.</para>
///
/// <para>What these cannot do, which is why <c>MembershipConsumedVisitPersistenceTests</c> gained the
/// Postgres half in #3118: <c>UseInMemoryDatabase</c> enforces no unique index, so nothing here can show
/// <c>ux_membership_consumed_visits_attendance</c> refusing a second draw. These prove the record is
/// written; only the container suite proves the database refuses the cross-membership case.</para>
///
/// <para>Note what the pre-existing suites did NOT catch, and why. "Marking twice does not consume twice"
/// passed throughout — but it was held up by attendance-level idempotency (a second MarkPresent returns
/// false and never reaches consumption), so it passed identically with the record never written and the
/// unique index never reached. A green test measuring something other than what it claims.</para>
/// </summary>
public sealed class ConsumedVisitPersistenceTests
{
    private static MembershipsDbContext NewContext(string dbName) =>
        new(new DbContextOptionsBuilder<MembershipsDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options);

    private static Membership NewMembership() =>
        Membership.Create(TenantId.New(), MembershipClientId.New(), "plan", 8,
            DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));

    [Fact]
    public void ConsumingAVisit_MarksTheRecordAdded_NotModified()
    {
        // The defect in one assertion. Modified means "a row that already exists", which for an entity
        // whose only columns are its key means EF writes nothing whatsoever.
        var db = NewContext(Guid.NewGuid().ToString());
        var membership = NewMembership();
        db.Add(membership);
        db.SaveChanges();

        membership.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), DateOnly.FromDateTime(DateTime.UtcNow), DateTimeOffset.UtcNow);
        db.ChangeTracker.DetectChanges();

        var entry = Assert.Single(db.ChangeTracker.Entries<ConsumedVisit>());
        Assert.Equal(EntityState.Added, entry.State);
    }

    [Fact]
    public void ConsumedVisit_SurvivesAReload()
    {
        // The guarantee the record exists for: the check must hold on a FRESH instance, which is what a
        // retry or a redelivered event arrives on.
        var dbName = Guid.NewGuid().ToString();
        var membership = NewMembership();
        var attendanceId = Guid.NewGuid();

        using (var db = NewContext(dbName))
        {
            db.Add(membership);
            db.SaveChanges();
        }

        using (var db = NewContext(dbName))
        {
            var loaded = db.Memberships.Single(m => m.Id == membership.Id);
            Assert.True(loaded.TryConsumeVisit(attendanceId, Guid.NewGuid(), DateOnly.FromDateTime(DateTime.UtcNow), DateTimeOffset.UtcNow));
            db.SaveChanges();
        }

        using (var db = NewContext(dbName))
        {
            var reloaded = db.Memberships.Single(m => m.Id == membership.Id);

            Assert.Equal(7, reloaded.RemainingVisits);
            // The half that was missing: the counter fell AND the record that makes the fall idempotent
            // was persisted. Asserting only the counter is what let this ship.
            Assert.Single(reloaded.ConsumedVisits);
            Assert.Equal(attendanceId, reloaded.ConsumedVisits.Single().AttendanceId);
        }
    }

    [Fact]
    public void ARedeliveredConsumption_DoesNotSpendASecondVisit()
    {
        // The whole point, end to end: the second attempt arrives on an instance that never saw the
        // first, and is refused by what was written rather than by what is remembered.
        var dbName = Guid.NewGuid().ToString();
        var membership = NewMembership();
        var attendanceId = Guid.NewGuid();

        using (var db = NewContext(dbName))
        {
            db.Add(membership);
            db.SaveChanges();
        }

        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var db = NewContext(dbName);
            var loaded = db.Memberships.Single(m => m.Id == membership.Id);
            loaded.TryConsumeVisit(attendanceId, Guid.NewGuid(), DateOnly.FromDateTime(DateTime.UtcNow), DateTimeOffset.UtcNow);
            db.SaveChanges();
        }

        using (var db = NewContext(dbName))
        {
            var reloaded = db.Memberships.Single(m => m.Id == membership.Id);

            Assert.Equal(7, reloaded.RemainingVisits);
            Assert.Single(reloaded.ConsumedVisits);
        }
    }
}
