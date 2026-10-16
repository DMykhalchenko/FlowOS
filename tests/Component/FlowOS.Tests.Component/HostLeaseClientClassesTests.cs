// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Leasing;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #6328 — the REAL client behind the lease sheet's classes list. A bUnit test with a fake IHostLeaseClient
// only proves the fake was called; which classes a lease lists is decided here.
public sealed class HostLeaseClientClassesTests
{
    private static readonly TenantId Landlord = TenantId.New();
    private static readonly PlatformActorId Grantee = new(Guid.NewGuid());
    private static readonly HallId Hall = HallId.New();
    private static readonly DateTimeOffset From = new(2026, 9, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset To = new(2026, 10, 1, 0, 0, 0, TimeSpan.Zero);

    private static ScheduleSlot Slot(string title, DateTimeOffset start) =>
        ScheduleSlot.CreateHistoricalFixture(Landlord, title, new TimeRange(start, start.AddHours(1)), 10, "Hatha", Hall,
            ownedBy: SlotOwner.Practitioner(Grantee));

    private static HostLeaseDto Lease(HostLeaseId id, long rateKopecks) => new(
        id.Value, Landlord.Value, string.Empty, Grantee.Value, "Марта", Hall.Value, "Great hall",
        From, To, rateKopecks, "Active", From, From, null, null);

    private static RentCharge ChargeFor(HostLeaseId lease, ScheduleSlot slot, long kopecks) =>
        RentCharge.Record(Landlord, RentPayer.Practitioner(Grantee), lease, OccurrenceRef.ForSlot(slot.Id.Value), kopecks, From);

    private static IHostLeaseClient BuildClient(IReadOnlyList<ScheduleSlot> slots, IReadOnlyList<RentCharge> charges)
    {
        var slotRepository = Substitute.For<IScheduleSlotRepository>();
        slotRepository.GetByIdsAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<ScheduleSlotId>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var ids = call.Arg<IReadOnlyCollection<ScheduleSlotId>>();
                return (IReadOnlyList<ScheduleSlot>)[.. slots.Where(s => s.TenantId == call.Arg<TenantId>() && ids.Contains(s.Id))];
            });
        slotRepository.GetInWindowAsync(Arg.Any<TenantId>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<ScheduleSlot>)[.. slots.Where(s =>
                s.TenantId == call.ArgAt<TenantId>(0)
                && s.ScheduledRange.StartUtc >= call.ArgAt<DateTimeOffset>(1)
                && s.ScheduledRange.StartUtc <= call.ArgAt<DateTimeOffset>(2))]);

        var chargeRepository = Substitute.For<IRentChargeRepository>();
        chargeRepository.ListForLeaseAsync(Arg.Any<TenantId>(), Arg.Any<HostLeaseId>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<RentCharge>)[.. charges.Where(c => c.TenantId == call.Arg<TenantId>() && c.LeaseId == call.Arg<HostLeaseId>())]);

        var services = new ServiceCollection();
        services.AddSingleton(slotRepository);
        services.AddSingleton(chargeRepository);
        services.AddScoped<GetSlotsByIdsQueryHandler>();
        services.AddScoped<GetLeasedSlotsInWindowQueryHandler>();
        return new HostLeaseClient(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            new FlowOS.Web.Scheduling.StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build()));
    }

    // The grant is resolved at the class's CREATION instant, so a class created under this lease but starting
    // after it ends is this lease's; one starting inside the window but charged to a renewal is not.
    [Fact]
    public async Task PaidLease_ListsExactlyTheClassesItsChargesWereRaisedFor_WithEachCharge()
    {
        var lease = HostLeaseId.New();
        var renewal = HostLeaseId.New();
        var inWindow = Slot("In window", From.AddDays(2));
        var startsAfterEnd = Slot("Starts after end", To.AddDays(3));
        var chargedToRenewal = Slot("Charged to renewal", From.AddDays(20));
        var cancelled = Slot("Cancelled", From.AddDays(5));
        var settled = ChargeFor(lease, inWindow, 60000);
        settled.Settle(From);
        var cancelledCharge = ChargeFor(lease, cancelled, 60000);
        cancelledCharge.Cancel("class_cancelled", From);

        var client = BuildClient(
            [inWindow, startsAfterEnd, chargedToRenewal, cancelled],
            [settled, ChargeFor(lease, startsAfterEnd, 60000), ChargeFor(renewal, chargedToRenewal, 70000), cancelledCharge]);

        var classes = await client.GetClassesAsync(Lease(lease, 60000), CancellationToken.None);

        Assert.Equal(["In window", "Starts after end"], classes.Select(c => c.Title).ToList());
        Assert.Equal((60000L, "Settled"), (classes[0].ChargeKopecks!.Value, classes[0].ChargeStatus));
        Assert.Equal("Due", classes[1].ChargeStatus);
    }

    [Fact]
    public async Task FreeLease_ListsTheGranteesClassesStartingInTheWindow_WithNoCharge()
    {
        var client = BuildClient([Slot("In window", From.AddDays(2)), Slot("After", To.AddDays(1))], []);

        var classes = await client.GetClassesAsync(Lease(HostLeaseId.New(), 0), CancellationToken.None);

        var only = Assert.Single(classes);
        Assert.Equal("In window", only.Title);
        Assert.Null(only.ChargeKopecks);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OccurrenceRef_RoundTripsTheSlotId_InBothGuidFormats(bool compact)
    {
        var id = Guid.NewGuid();
        var reference = compact ? $"slot-{id:N}" : OccurrenceRef.ForSlot(id);

        Assert.True(OccurrenceRef.TryGetSlotId(reference, out var parsed));
        Assert.Equal(id, parsed);
        Assert.False(OccurrenceRef.TryGetSlotId($"booking-{id}", out _));
    }
}
