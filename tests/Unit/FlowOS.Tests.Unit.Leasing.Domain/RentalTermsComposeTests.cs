// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.Rentals;
using Xunit;

namespace FlowOS.Tests.Unit.Leasing.Domain;

// DEC-381 — the rules live once, on the studio's row; a hall's row carries its two prices and whether it is for rent. What applies to a hall is the two put together.
public sealed class RentalTermsComposeTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 26, 12, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Studio = TenantId.New();
    private static readonly Guid Hall = Guid.NewGuid();
    private static readonly Guid Teacher = Guid.NewGuid();

    private static RentalTerms StudioRow() =>
        RentalTerms.Create(Studio, null, 30_000, 40_000, new TimeOnly(18, 0), 22 * 60, true, ConfirmationMode.Manual, 48, [Teacher], RentalHours.AllDay, false, Now, 120, false);

    // A hall row written with DIFFERENT rules on purpose: they must not show through.
    private static RentalTerms HallRow(bool rentable = true) =>
        RentalTerms.Create(Studio, Hall, 55_000, 66_000, new TimeOnly(17, 0), RentalHours.MinutesInDay, false, ConfirmationMode.Auto, 6, [], RentalHours.AllDay, rentable, Now.AddDays(-3), 30, true);

    [Fact]
    public void TheRulesAreTheStudios_AndThePricesAreTheHalls()
    {
        var composed = RentalTerms.Compose(StudioRow(), HallRow());

        Assert.Equal(55_000, composed.HourPriceKopecks);
        Assert.Equal(66_000, composed.EveningPriceKopecks);
        Assert.Equal(ConfirmationMode.Manual, composed.Confirmation);
        Assert.Equal(48, composed.FreeCancelHours);
        Assert.Equal(120, composed.MinimumMinutes);
        Assert.False(composed.OwnScheduleWins);
        Assert.Equal(new TimeOnly(18, 0), composed.EveningFrom);
        Assert.Equal(22 * 60, composed.EveningToMinutes);
        Assert.True(composed.WeekendAllDayEvening);
        Assert.Equal([Teacher], composed.FreeForActorIds);
        Assert.Equal(Hall, composed.HallId);
    }

    // Whether a hall is for rent is the hall's: the quota counts halls, and «Без оренди» is a choice about one of them.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RentabilityAndItsSinceAreTheHalls(bool rentable)
    {
        var hall = HallRow(rentable);

        var composed = RentalTerms.Compose(StudioRow(), hall);

        Assert.Equal(rentable, composed.IsRentable);
        Assert.Equal(hall.RentableSince, composed.RentableSince);
    }

    [Fact]
    public void WhenItWasLastChanged_IsTheLaterOfTheTwoRows()
    {
        var studio = StudioRow();
        studio.Update(30_000, 40_000, new TimeOnly(18, 0), 22 * 60, true, ConfirmationMode.Manual, 48, [Teacher], RentalHours.AllDay, false, Now.AddDays(5), 120, false);

        Assert.Equal(Now.AddDays(5), RentalTerms.Compose(studio, HallRow()).UpdatedAt);
    }

    // DEC-381 (owner, 2026-10-26 16:19) — a hall without a row of its own follows the studio's rules and prices and is NOT for rent: the studio's row never makes a hall rentable.
    [Fact]
    public void AHallWithoutARow_FollowsTheStudiosRulesAndPrices_ButIsNotForRent()
    {
        var studio = RentalTerms.Create(Studio, null, 30_000, 40_000, new TimeOnly(18, 0), 22 * 60, true, ConfirmationMode.Manual, 48, [Teacher], RentalHours.AllDay, true, Now, 120, false);

        var applies = RentalTerms.ForAHallWithoutARow(studio);

        Assert.False(applies.IsRentable);
        Assert.Null(applies.RentableSince);
        Assert.Equal(30_000, applies.HourPriceKopecks);
        Assert.Equal((48, 120, false), (applies.FreeCancelHours, applies.MinimumMinutes, applies.OwnScheduleWins));
        Assert.Null(applies.HallId);
    }

    // Nothing is shared with the rows it was made from: changing one must not reach the other, and it is not a thing to save.
    [Fact]
    public void TheResultIsADetachedCopy()
    {
        var studio = StudioRow();
        var composed = RentalTerms.Compose(studio, HallRow());

        studio.Update(30_000, 40_000, new TimeOnly(18, 0), 22 * 60, true, ConfirmationMode.Auto, 48, [], RentalHours.AllDay, false, Now.AddDays(1), 120, false);

        Assert.Equal([Teacher], composed.FreeForActorIds);
        Assert.Equal(ConfirmationMode.Manual, composed.Confirmation);
        Assert.Empty(composed.DomainEvents);
    }
}
