using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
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
public sealed class ScenarioWorldTests : IClassFixture<ScenarioWorld>
{
    // ONE world per class, not per fact — a container costs seconds and real memory, and xUnit runs
    // classes in parallel. Isolation between facts comes from each using its own TENANT, which is how
    // the real system separates studios (ADR-0002: one database, many tenants).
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
