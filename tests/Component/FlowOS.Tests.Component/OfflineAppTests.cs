// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// #14129 — the app with no network (boards Offline, ConnOffline).
public sealed class OfflineAppTests : FlowOSTestContext
{
    [Fact]
    public void TheStart_SaysWhatIsWrong_AndItsKeyAsksAgain()
    {
        var asked = 0;
        var cut = Render<OfflineStart>(p => p.Add(s => s.OnRetry, EventCallback.Factory.Create(this, () => asked++)));

        Assert.NotEmpty(cut.Find("[role=status] h1").TextContent.Trim());
        Assert.DoesNotContain("App.Offline", cut.Markup, StringComparison.Ordinal);
        cut.Find(".ofs-retry").Click();
        Assert.Equal(1, asked);
    }

    [Fact]
    public void TheBand_IsSaidAloud_AndOffersNoKey()
    {
        var cut = Render<ConnectionBand>();

        Assert.NotEmpty(cut.Find(".cb-band [role=status] b").TextContent.Trim());
        Assert.Empty(cut.FindAll("button, a"));
    }

    [Fact]
    public void WhenTheNetworkIsBack_AFailedScreenIsReadAgain_AndOneThatIsGoneIsNot()
    {
        var back = new ConnectionReturn();
        var read = 0;
        var cut = Render<FlowErrorState>(p => p
            .AddCascadingValue(back)
            .Add(s => s.Title, "t")
            .Add(s => s.OnRetry, EventCallback.Factory.Create(this, () => read++)));

        Assert.Equal(0, read);
        back.Tell();
        cut.WaitForAssertion(() => Assert.Equal(1, read));

        cut.FindComponent<ConnectionRetry>().Instance.Dispose();
        back.Tell();
        Assert.Equal(1, read);
    }
}
