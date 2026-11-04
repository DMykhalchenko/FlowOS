// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Payments;
using FlowOS.Web.Practitioner;

namespace FlowOS.Tests.Component;

public sealed class OlderDebtPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 4, 12, 0, 0, TimeSpan.Zero);

    private static DebtFeedItem DebtOfAge(int days) =>
        new(new HostDebtView(Guid.NewGuid(), "booking-x", Guid.NewGuid(), "Хатха-йога", 25000, 0, 25000, Now.AddDays(-days), "Марта", HasSettlementInFlight: false));

    [Theory]
    [InlineData(0, false)]
    [InlineData(30, false)]
    [InlineData(31, true)]
    [InlineData(400, true)]
    public void IsOlder_IsAMonthAfterTheDebtsDate(int days, bool expected) =>
        Assert.Equal(expected, OlderDebtPolicy.IsOlder(DebtOfAge(days), Now));

    [Theory]
    [InlineData(31, AgeUnit.Weeks, 4)]
    [InlineData(45, AgeUnit.Weeks, 6)]
    [InlineData(55, AgeUnit.Weeks, 7)]
    [InlineData(56, AgeUnit.Months, 1)]
    [InlineData(75, AgeUnit.Months, 2)]
    [InlineData(400, AgeUnit.Months, 13)]
    public void Age_IsWeeksUnderTwoMonths_ThenMonths(int days, AgeUnit unit, int count) =>
        Assert.Equal((unit, count), OlderDebtPolicy.Age(DebtOfAge(days), Now));
}
