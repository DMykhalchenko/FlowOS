using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using Client_ = FlowOS.Modules.CRM.Domain.Aggregates.Client;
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
using AttendanceClientId = FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId;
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
    private static readonly Guid Booked = Guid.NewGuid();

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
        IReadOnlyList<ScheduleSlot>? confirmedSlots = null,
        IReadOnlyList<Guid>? attendedAsSurrogate = null,
        IReadOnlyList<Guid>? attendedAsAccount = null,
        PlatformActorId? linkedActor = null,
        TrialOffer? slotOffer = null)
    {
        var policies = Substitute.For<ITenantTrialPolicyRepository>();
        policies.FindByTenantAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(policy);

        var bookings = Substitute.For<IBookingRepository>();
        bookings.GetConfirmedSlotIdsByClientAsync(Arg.Any<TenantId>(), Arg.Any<BookingClientId>(), Arg.Any<CancellationToken>())
            .Returns(confirmedSlotIds ?? []);

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetByIdsAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<ScheduleSlotId>>(), Arg.Any<CancellationToken>())
            .Returns(confirmedSlots ?? []);
        if (slotOffer is { } offer)
        {
            var booked = SlotIn(Discipline);
            booked.SetPaymentTerms(PaymentTerms.Create(PaymentTiming.Prepay, offer), hasBookings: false);
            slots.FindAsync(new ScheduleSlotId(Booked), Tenant, Arg.Any<CancellationToken>()).Returns(booked);
        }

        var occurrences = Substitute.For<IActOccurrenceRepository>();
        occurrences.ListAttendedSlotIdsBySubjectInTenantAsync(Arg.Any<TenantId>(), Arg.Any<TrustSubjectRef>(), Arg.Any<CancellationToken>())
            .Returns(call => call.ArgAt<TrustSubjectRef>(1) == TrustSubjectRef.From(Tenant, new AttendanceClientId(Client))
                ? attendedAsSurrogate ?? []
                : attendedAsAccount ?? []);

        var clients = Substitute.For<IClientRepository>();
        clients.FindAsync(Arg.Any<Modules.CRM.Domain.ValueObjects.ClientId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(linkedActor is { } actor ? Client_.CreateLinked(Tenant, actor, "anna@example.com") : null);

        return new TrialEligibilityLookup(
            new GetTrialClassPolicyQueryHandler(policies), bookings, slots, new GetAttendedSlotIdsBySubjectInTenantQueryHandler(occurrences), clients);
    }

    [Fact]
    public async Task Newcomer_PricedClass_FreePolicy_IsATrial()
    {
        var result = await Build(FreeEnabled())
            .ResolveAsync(Tenant, Client, Booked, Discipline, slotPriceKopecks: 10_000, slotEventType: "Class", CancellationToken.None);

        Assert.True(result.TrialApplies);
        Assert.False(result.HasPriorInDiscipline);
    }

    // #11190 (owner 22.11), #11986 (owner 02.12) — the trial price is for an ordinary group class, one-off or recurring. A newcomer to the discipline on a priced
    // Masterclass or Individual session is not offered it; the same newcomer on a Class or a Series is (the control below).
    [Theory]
    [InlineData("Masterclass")]
    [InlineData("Individual")]
    public async Task Newcomer_OnAnEventThatIsNotAnOrdinaryClass_IsNeverATrial_TheFullPriceStands(string eventType)
    {
        var result = await Build(FreeEnabled())
            .ResolveAsync(Tenant, Client, Booked, Discipline, slotPriceKopecks: 10_000, slotEventType: eventType, CancellationToken.None);

        Assert.Equal(TrialEligibility.None, result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("class")]
    public async Task Newcomer_WhenTheEventTypeIsNotSaidOrIsNotExactlyClass_IsNotATrial(string? eventType)
    {
        var result = await Build(FreeEnabled())
            .ResolveAsync(Tenant, Client, Booked, Discipline, slotPriceKopecks: 10_000, slotEventType: eventType, CancellationToken.None);

        Assert.False(result.TrialApplies);
    }

    // #11986 (owner 02.12, prod: a first-timer at Синтез paid 500 for a recurring class) — a Series is a weekly repeat of an ordinary class,
    // so a newcomer on it gets the trial price exactly as on a one-off Class.
    [Theory]
    [InlineData("Class")]
    [InlineData("Series")]
    public async Task Newcomer_OnAnOrdinaryClass_OneOffOrRecurring_StaysATrial(string eventType)
    {
        Assert.True((await Build(FreeEnabled())
            .ResolveAsync(Tenant, Client, Booked, Discipline, slotPriceKopecks: 10_000, slotEventType: eventType, CancellationToken.None)).TrialApplies);
    }

    [Fact]
    public async Task ReturningStudentInDiscipline_IsNotATrial_AndBooksNormally()
    {
        var result = await Build(
                FreeEnabled(),
                confirmedSlotIds: [new BookingSlotId(Guid.NewGuid())],
                confirmedSlots: [SlotIn(Discipline)])
            .ResolveAsync(Tenant, Client, Booked, Discipline, slotPriceKopecks: 10_000, slotEventType: "Class", CancellationToken.None);

        // Must NOT be a trial: a returning student books and pays normally, no exception.
        Assert.False(result.TrialApplies);
        Assert.True(result.HasPriorInDiscipline);
    }

    [Fact]
    public async Task ReturningStudentWithAttendanceAndNoBooking_IsNotATrial_ByTheirTenantLocalSubject()
    {
        var result = await Build(
                FreeEnabled(),
                confirmedSlots: [SlotIn(Discipline)],
                attendedAsSurrogate: [Guid.NewGuid()])
            .ResolveAsync(Tenant, Client, Booked, Discipline, slotPriceKopecks: 10_000, slotEventType: "Class", CancellationToken.None);

        Assert.False(result.TrialApplies);
        Assert.True(result.HasPriorInDiscipline);
    }

    [Fact]
    public async Task ReturningStudentWithAttendanceAndNoBooking_IsNotATrial_ByTheirLinkedAccount()
    {
        var result = await Build(
                FreeEnabled(),
                confirmedSlots: [SlotIn(Discipline)],
                attendedAsAccount: [Guid.NewGuid()],
                linkedActor: new PlatformActorId(Guid.NewGuid()))
            .ResolveAsync(Tenant, Client, Booked, Discipline, slotPriceKopecks: 10_000, slotEventType: "Class", CancellationToken.None);

        Assert.False(result.TrialApplies);
        Assert.True(result.HasPriorInDiscipline);
    }

    [Fact]
    public async Task ReturningStudentWithAttendance_DiscountedPolicy_IsNotOfferedTheFirstClassPrice()
    {
        var discounted = TenantTrialPolicy.Create(Tenant, enabled: true, TrialPricingMode.Discounted, 30_000, new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero));

        var result = await Build(discounted, confirmedSlots: [SlotIn(Discipline)], attendedAsSurrogate: [Guid.NewGuid()])
            .ResolveAsync(Tenant, Client, Booked, Discipline, slotPriceKopecks: 50_000, slotEventType: "Class", CancellationToken.None);

        Assert.False(result.TrialApplies);
        Assert.False(result.IsDiscounted);
        Assert.Null(result.DiscountedPriceKopecks);
    }

    [Fact]
    public async Task AttendanceInADifferentDiscipline_StillANewcomerHere()
    {
        var result = await Build(FreeEnabled(), confirmedSlots: [SlotIn("pilates")], attendedAsSurrogate: [Guid.NewGuid()])
            .ResolveAsync(Tenant, Client, Booked, Discipline, slotPriceKopecks: 10_000, slotEventType: "Class", CancellationToken.None);

        Assert.True(result.TrialApplies);
    }

    [Fact]
    public async Task PriorBookingInADifferentDiscipline_StillANewcomerHere()
    {
        var result = await Build(
                FreeEnabled(),
                confirmedSlotIds: [new BookingSlotId(Guid.NewGuid())],
                confirmedSlots: [SlotIn("pilates")])
            .ResolveAsync(Tenant, Client, Booked, Discipline, slotPriceKopecks: 10_000, slotEventType: "Class", CancellationToken.None);

        Assert.True(result.TrialApplies);
        Assert.False(result.HasPriorInDiscipline);
    }

    [Fact]
    public async Task PolicyDisabled_IsNotATrial()
    {
        var result = await Build(policy: null)
            .ResolveAsync(Tenant, Client, Booked, Discipline, slotPriceKopecks: 10_000, slotEventType: "Class", CancellationToken.None);

        Assert.False(result.TrialApplies);
        Assert.False(result.HasPriorInDiscipline);
    }

    [Fact]
    public async Task FreeClass_IsNotATrial()
    {
        var result = await Build(FreeEnabled())
            .ResolveAsync(Tenant, Client, Booked, Discipline, slotPriceKopecks: 0, slotEventType: "Class", CancellationToken.None);

        Assert.False(result.TrialApplies);
    }

    [Fact]
    public async Task ClassWithNoDiscipline_IsNotATrial()
    {
        var result = await Build(FreeEnabled())
            .ResolveAsync(Tenant, Client, Booked, slotDiscipline: null, slotPriceKopecks: 10_000, slotEventType: "Class", CancellationToken.None);

        Assert.False(result.TrialApplies);
    }

    // #3643 (Feature B) — Discounted mode is now honoured the same way Free is: a newcomer to the discipline
    // is offered the trial, and the result also says which mode it would be claimed under.
    [Fact]
    public async Task Newcomer_PricedClass_DiscountedPolicy_IsATrial_AndReportsDiscounted()
    {
        var discounted = TenantTrialPolicy.Create(Tenant, enabled: true, TrialPricingMode.Discounted, 15000, DateTimeOffset.UtcNow);

        var result = await Build(discounted)
            .ResolveAsync(Tenant, Client, Booked, Discipline, slotPriceKopecks: 20_000, slotEventType: "Class", CancellationToken.None);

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
            .ResolveAsync(Tenant, Client, Booked, Discipline, slotPriceKopecks: 10_000, slotEventType: "Class", CancellationToken.None);

        Assert.True(result.IsDiscounted);
        Assert.Equal(10_000, result.DiscountedPriceKopecks);
    }

    [Fact]
    public async Task Newcomer_PricedClass_FreePolicy_ReportsNotDiscounted()
    {
        var result = await Build(FreeEnabled())
            .ResolveAsync(Tenant, Client, Booked, Discipline, slotPriceKopecks: 10_000, slotEventType: "Class", CancellationToken.None);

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
            .ResolveAsync(Tenant, Client, Booked, Discipline, slotPriceKopecks: 10_000, slotEventType: "Class", CancellationToken.None);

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

    // #7424 (DEC-250 D21-K2) — the class's own offer prices the first class; only a class that offers nothing falls back to the studio.
    private static readonly DateTimeOffset PolicySetAt = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private static TenantTrialPolicy DiscountedEnabled(long priceKopecks)
        => TenantTrialPolicy.Create(Tenant, enabled: true, TrialPricingMode.Discounted, priceKopecks, PolicySetAt);

    private static TenantTrialPolicy Disabled()
        => TenantTrialPolicy.Create(Tenant, enabled: false, TrialPricingMode.Free, null, PolicySetAt);

    [Fact]
    public async Task Newcomer_SlotOffersAPercent_IsADiscountedTrial_AtTheClassPriceLessThePercent_EvenWithTheStudioPolicyOff()
    {
        var result = await Build(Disabled(), slotOffer: TrialOffer.OfPercent(30))
            .ResolveAsync(Tenant, Client, Booked, Discipline, slotPriceKopecks: 33_335, slotEventType: "Class", CancellationToken.None);

        Assert.Equal(new TrialEligibility(TrialApplies: true, HasPriorInDiscipline: false, IsDiscounted: true, DiscountedPriceKopecks: 23_335), result);
    }

    [Fact]
    public async Task Newcomer_SlotOffersAPercent_WinsOverTheStudiosFixedFirstClassPrice()
    {
        var result = await Build(DiscountedEnabled(10_000), slotOffer: TrialOffer.OfPercent(50))
            .ResolveAsync(Tenant, Client, Booked, Discipline, slotPriceKopecks: 50_000, slotEventType: "Class", CancellationToken.None);

        Assert.True(result.IsDiscounted);
        Assert.Equal(25_000, result.DiscountedPriceKopecks);
    }

    [Fact]
    public async Task Newcomer_SlotOffersAFreeClass_IsAFreeTrial_EvenWhereTheStudioWouldCharge()
    {
        var result = await Build(DiscountedEnabled(10_000), slotOffer: TrialOffer.Free)
            .ResolveAsync(Tenant, Client, Booked, Discipline, slotPriceKopecks: 50_000, slotEventType: "Class", CancellationToken.None);

        Assert.Equal(new TrialEligibility(TrialApplies: true, HasPriorInDiscipline: false, IsDiscounted: false, DiscountedPriceKopecks: null), result);
    }

    [Fact]
    public async Task Newcomer_SlotOffersNothing_TheStudiosFixedPriceStands()
    {
        var result = await Build(DiscountedEnabled(10_000), slotOffer: TrialOffer.None)
            .ResolveAsync(Tenant, Client, Booked, Discipline, slotPriceKopecks: 50_000, slotEventType: "Class", CancellationToken.None);

        Assert.True(result.IsDiscounted);
        Assert.Equal(10_000, result.DiscountedPriceKopecks);
    }

    [Fact]
    public async Task Newcomer_SlotOffersNothing_AndTheStudioPolicyIsOff_IsNoTrial()
    {
        var result = await Build(Disabled(), slotOffer: TrialOffer.None)
            .ResolveAsync(Tenant, Client, Booked, Discipline, slotPriceKopecks: 50_000, slotEventType: "Class", CancellationToken.None);

        Assert.Equal(TrialEligibility.None, result);
    }

    [Fact]
    public async Task ReturningStudent_OnASlotThatOffersAPercent_PaysTheFullPrice_AndIsToldNothingIsDiscounted()
    {
        var earlier = SlotIn(Discipline);
        var result = await Build(Disabled(), confirmedSlotIds: [new BookingSlotId(earlier.Id.Value)], confirmedSlots: [earlier], slotOffer: TrialOffer.OfPercent(30))
            .ResolveAsync(Tenant, Client, Booked, Discipline, slotPriceKopecks: 50_000, slotEventType: "Class", CancellationToken.None);

        Assert.Equal(new TrialEligibility(TrialApplies: false, HasPriorInDiscipline: true, IsDiscounted: false, DiscountedPriceKopecks: null), result);
    }

    [Theory]
    [InlineData("Masterclass")]
    [InlineData("Individual")]
    public async Task Newcomer_SlotOffersAPercent_OnAnEventThatIsNotAnOrdinaryClass_IsNoTrial(string eventType)
    {
        var result = await Build(Disabled(), slotOffer: TrialOffer.OfPercent(30))
            .ResolveAsync(Tenant, Client, Booked, Discipline, slotPriceKopecks: 50_000, slotEventType: eventType, CancellationToken.None);

        Assert.Equal(TrialEligibility.None, result);
    }
}
