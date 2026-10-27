// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.Rentals;
using Xunit;

namespace FlowOS.Tests.Unit.Leasing.Domain;

// D16-R6 / DEC-380 — «Свій розклад має пріоритет». On is what every row did before the setting, so it is the default; off is the host's choice.
public sealed class RentalTermsOwnScheduleTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 26, 12, 0, 0, TimeSpan.Zero);

    private static RentalTerms Create(bool? ownScheduleWins = null) =>
        ownScheduleWins is { } value
            ? RentalTerms.Create(TenantId.New(), null, 35_000, 45_000, new TimeOnly(18, 0), 22 * 60, false, ConfirmationMode.Manual, 24, [], RentalHours.AllDay, true, Now, RentalTerms.StepMinutes, value)
            : RentalTerms.Create(TenantId.New(), null, 35_000, 45_000, new TimeOnly(18, 0), 22 * 60, false, ConfirmationMode.Manual, 24, [], RentalHours.AllDay, true, Now);

    [Fact]
    public void WithoutTheSetting_TheOwnScheduleWins_AsItAlwaysDid()
    {
        Assert.True(Create().OwnScheduleWins);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Create_StoresTheSetting(bool wins)
    {
        Assert.Equal(wins, Create(wins).OwnScheduleWins);
    }

    [Fact]
    public void Update_ReplacesTheSetting_BothWays()
    {
        var terms = Create();

        terms.Update(35_000, 45_000, new TimeOnly(18, 0), 22 * 60, false, ConfirmationMode.Manual, 24, [], RentalHours.AllDay, true, Now.AddDays(1), RentalTerms.StepMinutes, ownScheduleWins: false);
        Assert.False(terms.OwnScheduleWins);

        terms.Update(35_000, 45_000, new TimeOnly(18, 0), 22 * 60, false, ConfirmationMode.Manual, 24, [], RentalHours.AllDay, true, Now.AddDays(2), RentalTerms.StepMinutes, ownScheduleWins: true);
        Assert.True(terms.OwnScheduleWins);
    }
}
