// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Localization;
using FlowOS.Web.Payments;
using Xunit;

namespace FlowOS.Tests.Component;

// #5892 — the money and lease state formatters returned hard-coded Ukrainian to every culture, so an
// English studio read «Не оплачено» in its feed. They now resolve through AdminText. These tests pin
// both cultures, because an assertion left on the ambient culture measures the machine, not the code.
public sealed class StateFormatterLocalizationTests
{
    private static readonly string[] StateKeys =
    [
        "State.Payment.Pending", "State.Payment.Completed", "State.Payment.Failed", "State.Payment.Refunded",
        "State.Payment.Accepted", "State.Payment.RefundOwed", "State.Payment.Expired",
        "State.Debt.Unpaid", "State.Debt.PartiallyPaid", "State.Credit.Overpayment",
        "State.RentCharge.Settled", "State.RentCharge.Waived", "State.RentCharge.Cancelled", "State.RentCharge.Default",
        "State.HostLease.Proposed", "State.HostLease.Expired", "State.HostLease.Active", "State.HostLease.Declined",
        "State.HostLease.Withdrawn", "State.HostLease.Ended", "State.HostLease.WholeVenue", "State.HostLease.Free",
        "State.PractitionerFallback", "State.StudioFallback",
    ];

    [Theory]
    [InlineData("en")]
    [InlineData("uk")]
    public void EveryStateKey_ResolvesInBothCultures_RatherThanFallingBackToTheKey(string culture)
    {
        using var scope = UiCultureScope.Use(culture);

        Assert.All(StateKeys, key => Assert.NotEqual(key, AdminText.Get(key)));
    }

    // The control for the test above: AdminText answers the key itself for a name it cannot find, so the
    // assertion above is able to fail.
    [Fact]
    public void UnknownKey_FallsBackToTheKey()
    {
        using var scope = UiCultureScope.Use("uk");

        Assert.Equal("State.NoSuchKey", AdminText.Get("State.NoSuchKey"));
    }

    [Theory]
    [InlineData("en", "Paid", "Unpaid", "Partly paid", "Overpayment")]
    [InlineData("uk", "Оплачено", "Не оплачено", "Оплачено частково", "Переплата")]
    public void Formatters_SpeakTheCircuitsCulture(string culture, string paid, string unpaid, string partly, string credit)
    {
        using var scope = UiCultureScope.Use(culture);

        Assert.Equal(paid, PaymentStatusFormatter.Localize("Completed"));
        Assert.Equal(unpaid, DebtStateFormatter.Localize(partiallySettled: false));
        Assert.Equal(partly, DebtStateFormatter.Localize(partiallySettled: true));
        Assert.Equal(credit, CreditStateFormatter.Localize());
    }

    // «списано» on a waived rent charge read, to the practitioner who pays, as "charged": the opposite.
    [Fact]
    public void WaivedRent_NeverReadsAsCharged()
    {
        using var scope = UiCultureScope.Use("uk");

        var waived = AdminText.Get("State.RentCharge.Waived");

        Assert.DoesNotContain("списано", waived, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("не стягується", waived, StringComparison.Ordinal);
    }
}
