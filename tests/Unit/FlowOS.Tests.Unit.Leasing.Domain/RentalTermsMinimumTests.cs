// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.Rentals;
using Xunit;

namespace FlowOS.Tests.Unit.Leasing.Domain;

// DEC-380 — the host sets the shortest rental («Мінімум» on HallRules): a whole number of 30-minute steps, from one step to a day.
public sealed class RentalTermsMinimumTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 26, 12, 0, 0, TimeSpan.Zero);

    private static RentalTerms Create(int? minimumMinutes = null) =>
        minimumMinutes is { } minimum
            ? RentalTerms.Create(TenantId.New(), null, 35_000, 45_000, new TimeOnly(18, 0), 22 * 60, false, ConfirmationMode.Manual, 24, [], RentalHours.AllDay, true, Now, minimum)
            : RentalTerms.Create(TenantId.New(), null, 35_000, 45_000, new TimeOnly(18, 0), 22 * 60, false, ConfirmationMode.Manual, 24, [], RentalHours.AllDay, true, Now);

    [Fact]
    public void WithoutAMinimum_TheTermsKeepTheRuleTheyAlwaysHad_OneStep()
    {
        Assert.Equal(RentalTerms.StepMinutes, Create().MinimumMinutes);
    }

    [Fact]
    public void TheFormsPreFill_IsOneHour()
    {
        Assert.Equal(60, RentalTerms.DefaultMinimumMinutes);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(90)]
    [InlineData(24 * 60)]
    public void Create_StoresAMinimumOnTheStepGrid(int minimum)
    {
        Assert.Equal(minimum, Create(minimum).MinimumMinutes);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-30)]
    [InlineData(15)]
    [InlineData(45)]
    [InlineData(24 * 60 + 30)]
    public void Create_RefusesAMinimumOffTheGridOrOutOfRange(int minimum)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Create(minimum));

        Assert.Equal("rental_terms.minimum_invalid", ex.Message);
    }

    [Fact]
    public void Update_ReplacesTheMinimum_AndRefusesABadOneWithoutChangingTheOld()
    {
        var terms = Create(60);

        terms.Update(35_000, 45_000, new TimeOnly(18, 0), 22 * 60, false, ConfirmationMode.Manual, 24, [], RentalHours.AllDay, true, Now.AddDays(1), 120);
        Assert.Equal(120, terms.MinimumMinutes);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            terms.Update(35_000, 45_000, new TimeOnly(18, 0), 22 * 60, false, ConfirmationMode.Manual, 24, [], RentalHours.AllDay, true, Now.AddDays(2), 50));
        Assert.Equal("rental_terms.minimum_invalid", ex.Message);
        Assert.Equal(120, terms.MinimumMinutes);
    }
}
