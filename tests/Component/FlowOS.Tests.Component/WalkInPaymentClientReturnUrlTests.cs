// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Attendance;
using Xunit;

namespace FlowOS.Tests.Component;

// #6438 (owner ruling 2026-09-27) — the payer returns to the event card of what they paid for, not the site
// root. BuildEventReturnUrl is the one line GenerateOnlineCheckoutHandler threads onto BOTH online rails
// (LiqPay and Monobank alike, via the shared GenerateOnlineCheckoutCommand.ReturnUrl), so a unit test on it
// covers both without standing up either provider.
public sealed class WalkInPaymentClientReturnUrlTests
{
    [Fact]
    public void BuildEventReturnUrl_PointsAtTheEventCard_NotANeutralPage()
    {
        var slotId = Guid.NewGuid();

        var returnUrl = WalkInPaymentClient.BuildEventReturnUrl("https://flowos.app", slotId);

        Assert.Equal($"https://flowos.app/me/event/{slotId}", returnUrl);
    }
}
