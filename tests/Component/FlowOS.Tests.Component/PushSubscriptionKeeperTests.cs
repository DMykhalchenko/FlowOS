// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// #10677 — a signed-in person whose browser already allows notifications gets a live subscription at start, with no visit to settings.
public sealed class PushSubscriptionKeeperTests : FlowOSTestContext
{
    [Fact]
    public void TheKeeper_AsksTheScriptToEnsureASubscription_OnceWhenItFirstRenders()
    {
        var cut = Render<PushSubscriptionKeeper>();
        cut.Render();

        JSInterop.VerifyInvoke("flowosEnsurePushOnStart", calledTimes: 1);
    }

    [Fact]
    public void TheKeeper_DrawsNothing()
    {
        var cut = Render<PushSubscriptionKeeper>();

        Assert.Empty(cut.Markup.Trim());
    }

    // The script is missing (an old cached bundle): the page must not break over a background nicety.
    [Fact]
    public void AMissingScript_DoesNotBreakThePage()
    {
        JSInterop.SetupVoid("flowosEnsurePushOnStart").SetException(new Microsoft.JSInterop.JSException("not defined"));

        var cut = Render<PushSubscriptionKeeper>();

        Assert.Empty(cut.Markup.Trim());
    }
}
