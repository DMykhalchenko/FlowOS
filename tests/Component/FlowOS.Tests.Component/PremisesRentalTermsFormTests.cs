// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Web.Components.Pages.Practitioner;
using Xunit;

namespace FlowOS.Tests.Component;

// #8274 — step 5's values as the form Leasing takes: kopecks, the evening that follows the hours, and what «Без оренди» still sends.
public sealed class PremisesRentalTermsFormTests
{
    private static bool Build(string hour, string evening, PremisesHoursChoice hours, bool rentable, out FlowOS.Modules.Leasing.Application.Commands.RentalTermsForm form, string freeCancel = "24") =>
        PremisesRentalTermsForm.TryBuild(hour, evening, hours, new HashSet<Guid>(), ConfirmationMode.Manual, freeCancel, rentable, out form);

    [Fact]
    public void WholeHryvnias_BecomeKopecks()
    {
        Assert.True(Build("300", "400", PremisesHoursChoice.Daily, true, out var form));

        Assert.Equal((30_000L, 40_000L), (form.HourPriceKopecks, form.EveningPriceKopecks));
    }

    [Fact]
    public void NoEveningPrice_IsTheHourPrice()
    {
        Assert.True(Build("300", "", PremisesHoursChoice.Daily, true, out var form));

        Assert.Equal(30_000L, form.EveningPriceKopecks);
    }

    [Fact]
    public void TheEveningWindow_FollowsTheHours_SoTheDomainDoesNotSendItBack()
    {
        Assert.True(Build("300", "", PremisesHoursChoice.Daily.WithDay(DayOfWeek.Monday, d => d with { To = "20:00" }), true, out var form));

        Assert.Equal((new TimeOnly(18, 0), 20 * 60), (form.EveningFrom, form.EveningToMinutes));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("0", false)]
    [InlineData("1000001", false)]
    [InlineData("1", true)]
    public void ARentableForm_NeedsAnHourPriceInRange(string hour, bool expected)
    {
        Assert.Equal(expected, Build(hour, "", PremisesHoursChoice.Daily, true, out _));
    }

    [Fact]
    public void NoRent_NeedsNoPrices_ButStillSendsARow()
    {
        Assert.True(Build("", "", PremisesHoursChoice.Daily, false, out var form));

        Assert.False(form.IsRentable);
        Assert.Equal(0, form.HourPriceKopecks);
    }

    [Theory]
    [InlineData("721")]
    [InlineData("-1")]
    [InlineData("2.5")]
    public void AFreeCancelWindowOutOfRange_IsRefusedEvenWithoutRent(string freeCancel)
    {
        Assert.False(Build("300", "", PremisesHoursChoice.Daily, false, out _, freeCancel));
    }
}
