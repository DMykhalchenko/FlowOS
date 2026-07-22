using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #2846 — the public class-calendar read for the anonymous discovery calendar: BookingOpen + Cancelled
// slots in the window (a class the studio planned and then cancelled is public information), with capacity
// + confirmed-booking count, status mapped to the public {Open, Cancelled}. DRAFT is internal and must
// never surface publicly — the one guarantee this read must not get wrong.
public sealed class GetPublicClassCalendarHandlerTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly HallId Space = HallId.New();

    private static ScheduleSlot NewSlot(string title)
        => ScheduleSlot.Create(Tenant, title, new TimeRange(Now.AddHours(1), Now.AddHours(2)), 10, "Hatha", Space);

    [Fact]
    public async Task ExcludesDraft_IncludesOpenAndCancelled_MapsStatus_AndCarriesBookedCount()
    {
        var draft = NewSlot("Secret draft");                                // stays Draft — internal

        var open = NewSlot("Morning Hatha");
        open.OpenBooking();                                                 // BookingOpen

        var cancelled = NewSlot("Cancelled Yin");
        cancelled.OpenBooking();
        cancelled.Cancel("studio_closed", Now);                            // Cancelled

        var repo = new FakeScheduleSlotRepository();
        await repo.AddAsync(draft, default);
        await repo.AddAsync(open, default);
        await repo.AddAsync(cancelled, default);

        var handler = new GetPublicClassCalendarHandler(repo);
        var result = await handler.HandleAsync(
            new GetPublicClassCalendarQuery(Tenant, Now, Now.AddDays(1)),
            id => Task.FromResult(id == open.Id.Value ? 4 : 0),            // 4 confirmed on the open slot
            default);

        // The DRAFT never leaks to the public read.
        Assert.DoesNotContain(result, s => s.Title == "Secret draft");
        Assert.Equal(2, result.Count);

        var openResult = result.Single(s => s.Id == open.Id.Value);
        Assert.Equal(PublicClassStatus.Open, openResult.Status);
        Assert.Equal(10, openResult.Capacity);
        Assert.Equal(4, openResult.BookedCount);                          // view derives Available = 6

        var cancelledResult = result.Single(s => s.Id == cancelled.Id.Value);
        Assert.Equal(PublicClassStatus.Cancelled, cancelledResult.Status);
    }

    [Fact]
    public async Task WindowScoped_TenantScoped()
    {
        var inWindow = NewSlot("In window");
        inWindow.OpenBooking();

        var otherTenant = ScheduleSlot.Create(new TenantId(Guid.NewGuid()), "Other tenant",
            new TimeRange(Now.AddHours(1), Now.AddHours(2)), 10, "Hatha", Space);
        otherTenant.OpenBooking();

        var repo = new FakeScheduleSlotRepository();
        await repo.AddAsync(inWindow, default);
        await repo.AddAsync(otherTenant, default);

        var handler = new GetPublicClassCalendarHandler(repo);
        var result = await handler.HandleAsync(
            new GetPublicClassCalendarQuery(Tenant, Now, Now.AddDays(1)),
            _ => Task.FromResult(0), default);

        Assert.Single(result);
        Assert.Equal("In window", result[0].Title);                       // other tenant's slot never appears
    }
}
