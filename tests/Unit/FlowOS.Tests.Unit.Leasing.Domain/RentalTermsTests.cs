using Xunit;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.Events;
using FlowOS.Modules.Leasing.Domain.Rentals;

namespace FlowOS.Tests.Unit.Leasing.Domain;

public sealed class RentalTermsTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeZoneInfo Kyiv = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");
    private readonly TenantId _landlord = TenantId.New();

    private RentalTerms Terms(
        long hour = 35_000, long evening = 45_000, TimeOnly? eveningFrom = null, int freeCancelHours = 24,
        IEnumerable<Guid>? freeFor = null, bool rentable = true, Guid? hallId = null,
        int eveningToMinutes = RentalHours.MinutesInDay, bool weekendAllDay = false, RentalHours? hours = null) =>
        RentalTerms.Create(
            _landlord, hallId, hour, evening, eveningFrom ?? new TimeOnly(17, 0), eveningToMinutes, weekendAllDay,
            ConfirmationMode.Manual, freeCancelHours, freeFor ?? [], hours ?? RentalHours.AllDay, rentable, Now);

    [Fact]
    public void Create_StoresEveryField_AndRaisesTermsSet()
    {
        var teacher = Guid.NewGuid();
        var hall = Guid.NewGuid();

        var terms = Terms(freeFor: [teacher], hallId: hall);

        Assert.Equal(_landlord, terms.TenantId);
        Assert.Equal(hall, terms.HallId);
        Assert.Equal(35_000, terms.HourPriceKopecks);
        Assert.Equal(45_000, terms.EveningPriceKopecks);
        Assert.Equal(new TimeOnly(17, 0), terms.EveningFrom);
        Assert.Equal(ConfirmationMode.Manual, terms.Confirmation);
        Assert.Equal(24, terms.FreeCancelHours);
        Assert.Equal([teacher], terms.FreeForActorIds);
        Assert.True(terms.IsRentable);
        var raised = Assert.IsType<RentalTermsSet>(Assert.Single(terms.DomainEvents));
        Assert.Equal(hall, raised.HallId);
    }

    [Fact]
    public void BecameRentable_IsTrueOnlyWhenTheHallGoesFromNotRentableToRentable()
    {
        var terms = Terms(rentable: false);
        Assert.False(Assert.IsType<RentalTermsSet>(Assert.Single(terms.DomainEvents)).BecameRentable);
        terms.ClearDomainEvents();

        Update(terms, rentable: true);
        Assert.True(Assert.IsType<RentalTermsSet>(Assert.Single(terms.DomainEvents)).BecameRentable);
        terms.ClearDomainEvents();

        Update(terms, rentable: true);
        Assert.False(Assert.IsType<RentalTermsSet>(Assert.Single(terms.DomainEvents)).BecameRentable);
        terms.ClearDomainEvents();

        Update(terms, rentable: false);
        Update(terms, rentable: true);
        Assert.True(Assert.IsType<RentalTermsSet>(terms.DomainEvents.Last()).BecameRentable);
    }

    private static void Update(RentalTerms terms, bool rentable) =>
        terms.Update(35_000, 45_000, new TimeOnly(17, 0), RentalHours.MinutesInDay, false, ConfirmationMode.Manual, 24, [], RentalHours.AllDay, rentable, Now.AddDays(1));

    [Fact]
    public void Update_ReplacesTheWholeForm()
    {
        var terms = Terms();
        var later = Now.AddDays(1);

        terms.Update(10_000, 12_000, new TimeOnly(18, 30), RentalHours.MinutesInDay, true, ConfirmationMode.Auto, 6, [], RentalHours.AllDay, isRentable: false, later);

        Assert.Equal(10_000, terms.HourPriceKopecks);
        Assert.Equal(new TimeOnly(18, 30), terms.EveningFrom);
        Assert.Equal(ConfirmationMode.Auto, terms.Confirmation);
        Assert.Equal(6, terms.FreeCancelHours);
        Assert.False(terms.IsRentable);
        Assert.Equal(later, terms.UpdatedAt);
    }

    [Theory]
    [InlineData(-1, 0, "rental_terms.price_negative")]
    [InlineData(0, -1, "rental_terms.price_negative")]
    [InlineData(0, 0, "rental_terms.rentable_needs_hour_price")]
    public void Create_RefusesBadPrices(long hour, long evening, string error)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Terms(hour, evening));
        Assert.Equal(error, ex.Message);
    }

    [Fact]
    public void AHallThatIsNotRentable_NeedsNoPrice()
    {
        var terms = Terms(hour: 0, evening: 0, rentable: false);
        Assert.False(terms.IsRentable);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(RentalTerms.MaxFreeCancelHours + 1)]
    public void FreeCancelHours_MustBeWithinRange(int hours)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Terms(freeCancelHours: hours));
        Assert.Equal("rental_terms.free_cancel_hours_out_of_range", ex.Message);
    }

    [Fact]
    public void EveningFrom_MustBeWholeMinutes()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Terms(eveningFrom: new TimeOnly(17, 0, 30)));
        Assert.Equal("rental_terms.evening_from_invalid", ex.Message);
    }

    [Fact]
    public void EveningFrom_AcceptsTheWholeDayRange()
    {
        Assert.Equal(new TimeOnly(0, 0), Terms(eveningFrom: new TimeOnly(0, 0)).EveningFrom);
        // The last start that leaves a whole step before midnight: the evening bounds sit on the half-hour grid (#7981).
        Assert.Equal(new TimeOnly(23, 30), Terms(eveningFrom: new TimeOnly(23, 30)).EveningFrom);
    }

    [Fact]
    public void FreeFor_IsDeduplicated_AndRefusesAnEmptyId()
    {
        var teacher = Guid.NewGuid();
        Assert.Single(Terms(freeFor: [teacher, teacher]).FreeForActorIds);

        var ex = Assert.Throws<InvalidOperationException>(() => Terms(freeFor: [Guid.Empty]));
        Assert.Equal("rental_terms.free_for_actor_invalid", ex.Message);
    }

    [Fact]
    public void IsFreeFor_MatchesOnlyTheListedTeacher()
    {
        var teacher = Guid.NewGuid();
        var terms = Terms(freeFor: [teacher]);

        Assert.True(terms.IsFreeFor(teacher));
        Assert.False(terms.IsFreeFor(Guid.NewGuid()));
    }

    [Fact]
    public void AnEmptyHallId_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Terms(hallId: Guid.Empty));
        Assert.Equal("rental_terms.hall_id_invalid", ex.Message);
    }

    // The window: earlier than FreeCancelHours is free, later is not, and the exact edge is free.
    [Fact]
    public void FreeToCancel_IsInclusiveAtTheEdge()
    {
        var terms = Terms(freeCancelHours: 24);
        var start = Now.AddDays(3);

        Assert.True(terms.IsFreeToCancel(start, start.AddHours(-25)));
        Assert.True(terms.IsFreeToCancel(start, start.AddHours(-24)));
        Assert.False(terms.IsFreeToCancel(start, start.AddHours(-24).AddSeconds(1)));
    }

    [Fact]
    public void AZeroHourWindow_MakesEveryCancellationBeforeTheStartFree()
    {
        var terms = Terms(freeCancelHours: 0);
        var start = Now.AddDays(1);

        Assert.True(terms.IsFreeToCancel(start, start.AddMinutes(-1)));
        Assert.False(terms.IsFreeToCancel(start, start.AddMinutes(1)));
    }

    // «1,5 ч × 350 = 525 ₴» (D18-C1): a daytime window of 90 minutes at 350 ₴/h.
    [Fact]
    public void PriceOf_ADaytimeWindow_IsHoursTimesTheHourRate()
    {
        var terms = Terms(hour: 35_000);
        var start = Local(2026, 10, 14, 10, 0);

        Assert.Equal(52_500, terms.PriceOf(start, start.AddMinutes(90), Kyiv));
    }

    [Fact]
    public void PriceOf_AnEveningWindow_UsesTheEveningRate()
    {
        var terms = Terms(hour: 35_000, evening: 45_000);
        var start = Local(2026, 10, 14, 18, 0);

        Assert.Equal(45_000, terms.PriceOf(start, start.AddHours(1), Kyiv));
    }

    // 16:00-18:00 with the threshold at 17:00: one hour of each rate. The threshold is the LOCAL wall clock.
    [Fact]
    public void PriceOf_AWindowCrossingTheThreshold_SplitsAtIt()
    {
        var terms = Terms(hour: 35_000, evening: 45_000);
        var start = Local(2026, 10, 14, 16, 0);

        Assert.Equal(80_000, terms.PriceOf(start, start.AddHours(2), Kyiv));
    }

    [Fact]
    public void PriceOf_FollowsTheHostsEveningFrom_NotTheDefault()
    {
        var terms = Terms(hour: 35_000, evening: 45_000, eveningFrom: new TimeOnly(19, 0));
        var start = Local(2026, 10, 14, 18, 0);

        Assert.Equal(80_000, terms.PriceOf(start, start.AddHours(2), Kyiv));
    }

    // The same instants priced in a zone three hours earlier fall before the threshold: it is read on the hall's clock.
    [Fact]
    public void PriceOf_ReadsTheThresholdOnTheHallsClock()
    {
        var terms = Terms(hour: 35_000, evening: 45_000);
        var start = Local(2026, 10, 14, 18, 0);

        Assert.Equal(35_000, terms.PriceOf(start, start.AddHours(1), TimeZoneInfo.Utc));
    }

    [Fact]
    public void PriceOf_RoundsHalfUpOnceAtTheEnd()
    {
        var terms = Terms(hour: 35_001);
        var start = Local(2026, 10, 14, 10, 0);

        // 30 min × 35 001 / 60 = 17 500.5 → 17 501
        Assert.Equal(17_501, terms.PriceOf(start, start.AddMinutes(30), Kyiv));
    }

    [Fact]
    public void PriceOf_AnEmptyWindow_IsRefused()
    {
        var start = Local(2026, 10, 14, 10, 0);
        var ex = Assert.Throws<InvalidOperationException>(() => Terms().PriceOf(start, start, Kyiv));
        Assert.Equal("rental_terms.window_empty", ex.Message);
    }

    private static DateTimeOffset Local(int y, int m, int d, int h, int min)
    {
        var local = new DateTime(y, m, d, h, min, 0, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, Kyiv.GetUtcOffset(local)).ToUniversalTime();
    }
}
