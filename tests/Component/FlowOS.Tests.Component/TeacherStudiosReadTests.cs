using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.People;
using FlowOS.Web.Security;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #13594 — «У студіях»: only a studio that is somebody else's, with the rhythm of the teacher's classes there.
public sealed class TeacherStudiosReadTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

    private readonly PlatformActorId _teacher = PlatformActorId.New();

    private static ScheduleSlot Slot(TenantId? tenant, int daysAgo)
    {
        var start = Now.AddDays(-daysAgo);
        var slot = ScheduleSlot.CreateHistoricalFixture(tenant, "Yin", new TimeRange(start, start.AddHours(1)), 10, "yoga", null, ownedBy: tenant is { } t ? SlotOwner.Studio(t) : null, location: "Studio");
        slot.OpenBooking(silent: true, nowUtc: start.AddDays(-7));
        return slot;
    }

    [Fact]
    public async Task ListsTheForeignStudio_WithItsWeeklyRhythm_AndNotTheTeachersOwnSpace()
    {
        var foreign = new TenantId(Guid.NewGuid());
        var own = new TenantId(Guid.NewGuid());
        // Sixteen classes over the eight weeks read — two a week.
        var slots = Enumerable.Range(0, 16).Select(i => Slot(foreign, i + 1)).Append(Slot(own, 2)).ToList();

        var repository = Substitute.For<IScheduleSlotRepository>();
        repository.GetOwnedOrLedInWindowAsync(_teacher, Arg.Any<IReadOnlyList<StudioInstructorId>>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ScheduleSlot>>(slots));
        var instructors = Substitute.For<IStudioInstructorRepository>();
        instructors.GetByLinkedActorIdsAsync(Arg.Any<IReadOnlyList<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<StudioInstructor>>([]));
        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindAsync(foreign, Arg.Any<CancellationToken>()).Returns(Tenant.Create(foreign, "Тиша", "tysha"));

        var services = new ServiceCollection()
            .AddSingleton(repository).AddSingleton(instructors).AddSingleton(tenants).AddScoped<GetLeaderClassesQueryHandler>()
            .BuildServiceProvider();

        var studios = await new PeopleClient(services.GetRequiredService<IServiceScopeFactory>(), Substitute.For<ISpaceStaffGuard>())
            .GetTeacherStudiosAsync(_teacher, [own], Now, CancellationToken.None);

        var studio = Assert.Single(studios);
        Assert.Equal(("Тиша", "tysha", 2), (studio.Name, studio.Slug, studio.PerWeek));
    }
}
