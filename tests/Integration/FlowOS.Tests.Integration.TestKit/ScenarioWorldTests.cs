using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.TestKit;

// #2987 — the kit's own guard. Three scenarios (#2988/#2989/#2990) are about to be built on this world,
// so a fault here would surface as three unrelated-looking failures in three unrelated-looking files.
[Trait("Category", "RequiresContainer")]
[Collection(ScenarioCollection.Name)]
public sealed class ScenarioWorldTests
{
    // ONE world for the whole assembly (ScenarioCollection). Isolation comes from each fact using
    // its own TENANT, never from a separate container — the same way one production database serves
    // every studio (ADR-0002).
    private readonly ScenarioWorld _world;

    public ScenarioWorldTests(ScenarioWorld world) => _world = world;

    [Fact]
    public async Task World_StandsUpEveryModuleSchema_TheMoneyPathTouches()
    {
        var world = _world;

        // Each context is queried, not merely constructed: a migration that ran against the wrong
        // database, or a schema that silently did not apply, is invisible until something reads it.
        await using (var platform = new PlatformDbContext(world.OptionsFor<PlatformDbContext>()))
            Assert.True(await platform.Database.CanConnectAsync());

        await using (var scheduling = new SchedulingDbContext(world.OptionsFor<SchedulingDbContext>()))
            Assert.Empty(await scheduling.ScheduleSlots.ToListAsync());

        await using (var booking = new BookingDbContext(world.OptionsFor<BookingDbContext>()))
            Assert.Empty(await booking.Bookings.ToListAsync());

        await using (var crm = new CrmDbContext(world.OptionsFor<CrmDbContext>()))
            Assert.Empty(await crm.Clients.ToListAsync());

        await using (var payments = new PaymentsDbContext(world.OptionsFor<PaymentsDbContext>()))
            Assert.Empty(await payments.Payments.ToListAsync());
    }

    // #3692 — the assertion the world had no way to make about itself.
    //
    // Notifications is the module that proved the world could stand a context up and leave it EMPTY:
    // it shares the migration id `20260602192611_InitialSchema` with CRM, so under one shared history
    // table its schema was skipped rather than applied.
    //
    // What this test can and cannot do, measured rather than assumed. Putting BOTH colliding contexts
    // back on one history table reproduces the bug — and it takes down the whole assembly, this test
    // included, because the world is a collection fixture and a later Notifications migration throws
    // while altering the table that was never created. So here it is one red among five, not the
    // diagnosis. Its own worth is the quieter case: a module whose skipped migrations never alter
    // anything afterwards migrates in SILENCE, and then only a read distinguishes an applied schema
    // from an absent one — `MigrateAsync` returns happily either way, and so does `CanConnectAsync`,
    // because the database is fine; it is one module's tables that are missing.
    //
    // Moving only ONE of the two back leaves the suite GREEN, which is worth knowing before trusting a
    // mutation here: the defect is two contexts sharing a history table, not any single wrong schema.
    [Fact]
    public async Task World_AppliesEachModulesOwnMigrations_EvenWhenTwoShareAMigrationId()
    {
        var world = _world;

        await using var notifications = new NotificationsDbContext(world.OptionsFor<NotificationsDbContext>());
        Assert.Empty(await notifications.Notifications.ToListAsync());

        // The control: CRM carries the colliding id and is migrated FIRST, so it stays readable in the
        // broken state too. Asserting only Notifications would pass for a world that had quietly stopped
        // migrating CRM instead.
        await using var crm = new CrmDbContext(world.OptionsFor<CrmDbContext>());
        Assert.Empty(await crm.Clients.ToListAsync());
    }

    // The ordering trap this kit exists to hide (#2579): the outbox table must exist before any module
    // migration, because every write raises domain events into it inside the same SaveChanges. If the
    // kit ever regresses that ordering, a scenario cannot persist anything at all — and the error it
    // produces points at the module, not at the fixture.
    [Fact]
    public async Task World_HasTheOutboxTable_SoAModuleWriteCanPersistAtAll()
    {
        var world = _world;
        await using var payments = new PaymentsDbContext(world.OptionsFor<PaymentsDbContext>());

        var outboxRows = await payments.Database
            .SqlQuery<int>($"select count(*)::int from flowos.outbox_messages")
            .ToListAsync();

        Assert.Equal(0, Assert.Single(outboxRows));
    }

    // Time is the scenario's, not the wall clock's. A suite that is flaky one hour a day teaches people
    // to re-run it, which is how a real failure gets re-run away.
    [Fact]
    public async Task Clock_IsDeterministic_AndDoesNotDependOnWhenTheSuiteRuns()
    {
        var world = _world;

        var tomorrowTen = world.Clock.Tomorrow(10);

        Assert.Equal(10, tomorrowTen.Hour);
        Assert.Equal(world.Clock.Now.Date.AddDays(1), tomorrowTen.Date);
        Assert.True(tomorrowTen > world.Clock.Now);
    }
}
