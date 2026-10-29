using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using NSubstitute;
using Xunit;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #3257 (Feature A #3238) — the free-trial decision composed in the host across Payments/Booking/Scheduling.
// A newcomer to a priced class's discipline under an enabled Free-mode policy is offered a (free, uncharged)
// trial; a returning student in that discipline is not, and books normally.
public sealed class TrialEligibilityLookupTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly Guid Client = Guid.NewGuid();
    private const string Discipline = "hatha-yoga";

    private static TenantTrialPolicy FreeEnabled()
        => TenantTrialPolicy.Create(Tenant, enabled: true, TrialPricingMode.Free, null, DateTimeOffset.UtcNow);

    private static ScheduleSlot SlotIn(string discipline)
        => ScheduleSlot.Create(
            Tenant, "Class",
            new TimeRange(DateTimeOffset.UtcNow.AddHours(2), DateTimeOffset.UtcNow.AddHours(3)),
            10, discipline, HallId.New());

    private static TrialEligibilityLookup Build(
        TenantTrialPolicy? policy,
        IReadOnlyList<BookingSlotId>? confirmedSlotIds = null,
        IReadOnlyList<ScheduleSlot>? confirmedSlots = null)
    {
        var policies = Substitute.For<ITenantTrialPolicyRepository>();
        policies.FindByTenantAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(policy);

        var bookings = Substitute.For<IBookingRepository>();
        bookings.GetConfirmedSlotIdsByClientAsync(Arg.Any<TenantId>(), Arg.Any<BookingClientId>(), Arg.Any<CancellationToken>())
            .Returns(confirmedSlotIds ?? []);

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetByIdsAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<ScheduleSlotId>>(), Arg.Any<CancellationToken>())
            .Returns(confirmedSlots ?? []);

        return new TrialEligibilityLookup(new GetTrialClassPolicyQueryHandler(policies), bookings, slots);
    }

    [Fact]
    public async Task Newcomer_PricedClass_FreePolicy_IsATrial()
    {
        var result = await Build(FreeEnabled())
            .ResolveAsync(Tenant, Client, Discipline, slotPriceKopecks: 10_000, CancellationToken.None);

        Assert.True(result.TrialApplies);
        Assert.False(result.HasPriorInDiscipline);
    }

    [Fact]
    public async Task ReturningStudentInDiscipline_IsNotATrial_AndBooksNormally()
    {
        var result = await Build(
                FreeEnabled(),
                confirmedSlotIds: [new BookingSlotId(Guid.NewGuid())],
                confirmedSlots: [SlotIn(Discipline)])
            .ResolveAsync(Tenant, Client, Discipline, slotPriceKopecks: 10_000, CancellationToken.None);

        // Must NOT be a trial: a returning student books and pays normally, no exception.
        Assert.False(result.TrialApplies);
        Assert.True(result.HasPriorInDiscipline);
    }

    [Fact]
    public async Task PriorBookingInADifferentDiscipline_StillANewcomerHere()
    {
        var result = await Build(
                FreeEnabled(),
                confirmedSlotIds: [new BookingSlotId(Guid.NewGuid())],
                confirmedSlots: [SlotIn("pilates")])
            .ResolveAsync(Tenant, Client, Discipline, slotPriceKopecks: 10_000, CancellationToken.None);

        Assert.True(result.TrialApplies);
        Assert.False(result.HasPriorInDiscipline);
    }

    [Fact]
    public async Task PolicyDisabled_IsNotATrial()
    {
        var result = await Build(policy: null)
            .ResolveAsync(Tenant, Client, Discipline, slotPriceKopecks: 10_000, CancellationToken.None);

        Assert.False(result.TrialApplies);
        Assert.False(result.HasPriorInDiscipline);
    }

    [Fact]
    public async Task FreeClass_IsNotATrial()
    {
        var result = await Build(FreeEnabled())
            .ResolveAsync(Tenant, Client, Discipline, slotPriceKopecks: 0, CancellationToken.None);

        Assert.False(result.TrialApplies);
    }

    [Fact]
    public async Task ClassWithNoDiscipline_IsNotATrial()
    {
        var result = await Build(FreeEnabled())
            .ResolveAsync(Tenant, Client, slotDiscipline: null, slotPriceKopecks: 10_000, CancellationToken.None);

        Assert.False(result.TrialApplies);
    }

    // #3643 (Feature B) — Discounted mode is now honoured the same way Free is: a newcomer to the discipline
    // is offered the trial, and the result also says which mode it would be claimed under.
    [Fact]
    public async Task Newcomer_PricedClass_DiscountedPolicy_IsATrial_AndReportsDiscounted()
    {
        var discounted = TenantTrialPolicy.Create(Tenant, enabled: true, TrialPricingMode.Discounted, 15000, DateTimeOffset.UtcNow);

        var result = await Build(discounted)
            .ResolveAsync(Tenant, Client, Discipline, slotPriceKopecks: 20_000, CancellationToken.None);

        Assert.True(result.TrialApplies);
        Assert.True(result.IsDiscounted);
        Assert.Equal(15000, result.DiscountedPriceKopecks);
    }

    // #9042 — the studio's fixed first-class price is not capped by the policy, so a class cheaper than it
    // used to show a «discount» above its own price (100 struck through, 150 in bold).
    [Fact]
    public async Task Newcomer_ClassCheaperThanDiscountedPrice_IsCappedAtTheClassPrice()
    {
        var discounted = TenantTrialPolicy.Create(Tenant, enabled: true, TrialPricingMode.Discounted, 15000, new DateTimeOffset(2026, 10, 29, 12, 0, 0, TimeSpan.Zero));

        var result = await Build(discounted)
            .ResolveAsync(Tenant, Client, Discipline, slotPriceKopecks: 10_000, CancellationToken.None);

        Assert.True(result.IsDiscounted);
        Assert.Equal(10_000, result.DiscountedPriceKopecks);
    }

    [Fact]
    public async Task Newcomer_PricedClass_FreePolicy_ReportsNotDiscounted()
    {
        var result = await Build(FreeEnabled())
            .ResolveAsync(Tenant, Client, Discipline, slotPriceKopecks: 10_000, CancellationToken.None);

        Assert.False(result.IsDiscounted);
        Assert.Null(result.DiscountedPriceKopecks);
    }

    [Fact]
    public async Task ReturningStudentInDiscipline_UnderDiscountedPolicy_IsNotATrial()
    {
        var discounted = TenantTrialPolicy.Create(Tenant, enabled: true, TrialPricingMode.Discounted, 15000, DateTimeOffset.UtcNow);

        var result = await Build(
                discounted,
                confirmedSlotIds: [new BookingSlotId(Guid.NewGuid())],
                confirmedSlots: [SlotIn(Discipline)])
            .ResolveAsync(Tenant, Client, Discipline, slotPriceKopecks: 10_000, CancellationToken.None);

        Assert.False(result.TrialApplies);
        Assert.True(result.HasPriorInDiscipline);

        // #3771 — IsDiscounted is a TENANT fact (policy.Mode) gated by the VIEWER's own eligibility
        // (TrialApplies), not the policy alone. Reporting IsDiscounted=true here — as it did before this
        // fix — is what let a returning student see a discounted price they had no right to, and then made
        // CreateBookingCommand carry TrialIsDiscounted=true alongside TrialRequested=false, a combination
        // Booking.Create refuses outright (trial.discounted_flag_without_trial): the booking failed with no
        // explanation, purely because the tenant happened to run a Discounted-mode policy.
        Assert.False(result.IsDiscounted);
        Assert.Null(result.DiscountedPriceKopecks);
    }
}
