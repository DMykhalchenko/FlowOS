// SPDX-License-Identifier: Apache-2.0
using Xunit;
using FlowOS.App.DeepLinks;

namespace FlowOS.Tests.Unit.App;

// The waiting link is static, as the app has one; the tests of one class run one after another.
public sealed class ShellLinksTests
{
    private const string First = "https://flowos.in.ua/me/feed";
    private const string Second = "https://flowos.in.ua/discover";

    [Fact]
    public void ALinkTheViewWasNotReadyFor_WaitsWithoutBeingToldAgain_AndANewerOneWins()
    {
        var told = 0;
        void NotReady()
        {
            // A second telling is the endless round itself: stop at it instead of ending the test process.
            if (++told > 1) return;
            ShellLinks.PutBack(ShellLinks.Take()!);
        }

        ShellLinks.Arrived += NotReady;
        try
        {
            ShellLinks.Offer(First);
        }
        finally
        {
            ShellLinks.Arrived -= NotReady;
        }

        Assert.Equal(1, told);
        Assert.Equal(First, ShellLinks.Take());
        Assert.Null(ShellLinks.Take());

        ShellLinks.Offer(Second);
        ShellLinks.PutBack(First);
        Assert.Equal(Second, ShellLinks.Take());
    }

    [Fact]
    public void ALinkThatWaits_IsToldWhenTheRouterIsDrawn_AndNothingIsToldWithoutOne()
    {
        ShellLinks.SetRouterReady(false);
        ShellLinks.Offer(First);
        var told = 0;
        void Take() => told += ShellLinks.RouterReady && ShellLinks.Take() is not null ? 1 : 100;

        ShellLinks.Arrived += Take;
        try
        {
            ShellLinks.SetRouterReady(true);
            ShellLinks.SetRouterReady(false);
            ShellLinks.SetRouterReady(true);
        }
        finally
        {
            ShellLinks.Arrived -= Take;
            ShellLinks.SetRouterReady(false);
        }

        Assert.Equal(1, told);
    }
}
