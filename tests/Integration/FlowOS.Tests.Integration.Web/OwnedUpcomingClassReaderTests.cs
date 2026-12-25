using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// DEC-392 — «Наступне» on the card of a teacher's student is the soonest class the teacher OWNS among the student's own slots: a studio's class (even one the teacher leads), a class of
/// another teacher, a cancelled one, one that has begun, and a slot that is not in the given set are not it.
/// </summary>
[Trait("Category", "RequiresContainer")]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class OwnedUpcomingClassReaderTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2099, 6, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_owned_upcoming_test_" + Guid.NewGuid().ToString("N");
    private DbContextOptions<SchedulingDbContext> _options = default!;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        _options = new DbContextOptionsBuilder<SchedulingDbContext>().UseNpgsql(_postgres.GetConnectionString(_databaseName)).Options;
        await using var ctx = new SchedulingDbContext(_options);
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static ScheduleSlot Own(PlatformActorId owner, string title, DateTimeOffset start, bool open = true)
    {
        var slot = ScheduleSlot.Create(
            null, title, new TimeRange(start, start.AddMinutes(60)), 10, "yoga", null, null, location: "Park", ownedBy: SlotOwner.Practitioner(owner));
        if (open)
            slot.OpenBooking(location: "Park", nowUtc: Now.AddDays(-30));
        return slot;
    }

    private async Task SaveAsync(params ScheduleSlot[] slots)
    {
        await using var ctx = new SchedulingDbContext(_options);
        ctx.Set<ScheduleSlot>().AddRange(slots);
        await ctx.SaveChangesAsync();
    }

    private async Task<OwnedUpcomingClass?> SoonestAsync(PlatformActorId owner, IEnumerable<ScheduleSlot> among)
    {
        await using var ctx = new SchedulingDbContext(_options);
        return await new OwnedUpcomingClassReader(ctx).GetSoonestAsync(owner, [.. among.Select(s => s.Id.Value)], Now, CancellationToken.None);
    }

    [Fact]
    public async Task TheSoonestOwnedClassAmongTheGivenSlotsIsReturned_AndNothingElse()
    {
        var teacher = PlatformActorId.New();
        var other = PlatformActorId.New();
        var soon = Own(teacher, "Вечірня віньяса", Now.AddDays(2));
        var later = Own(teacher, "Ранкова практика", Now.AddDays(9));
        var begun = Own(teacher, "Вже було", Now.AddHours(-3));
        var othersClass = Own(other, "Чужа", Now.AddDays(1));
        var draft = Own(teacher, "Чернетка", Now.AddHours(5), open: false);
        var notBooked = Own(teacher, "Не записаний", Now.AddHours(1));
        await SaveAsync(soon, later, begun, othersClass, draft, notBooked);

        var next = await SoonestAsync(teacher, [later, soon, begun, othersClass, draft]);

        Assert.NotNull(next);
        Assert.Equal(soon.Id.Value, next.SlotId);
        Assert.Equal("Вечірня віньяса", next.Title);
        Assert.Equal("Park", next.Place);
        Assert.False(next.Online);
        Assert.Null(await SoonestAsync(teacher, [begun, othersClass, draft]));
        Assert.Null(await SoonestAsync(teacher, []));
    }

    [Fact]
    public async Task AStudiosClassIsNotTheTeachersEvenWhenTheyLeadIt()
    {
        var teacher = PlatformActorId.New();
        var studio = TenantId.New();
        var studiosClass = ScheduleSlot.Create(studio, "Клас студії", new TimeRange(Now.AddDays(1), Now.AddDays(1).AddMinutes(60)), 10, "yoga", HallId.New(), null);
        studiosClass.OpenBooking(nowUtc: Now.AddDays(-30));
        await SaveAsync(studiosClass);

        Assert.Null(await SoonestAsync(teacher, [studiosClass]));
    }
}
