// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Tests.Component;

public sealed class FlowRevealedMessageTests : BunitContext
{
    private BunitJSModuleInterop Module() =>
        JSInterop.SetupModule($"./js/reveal.js?v={FlowOS.Web.AssetVersion.Current}");

    [Fact]
    public void ANewMessage_IsRevealedOnce_AndTheSameOnePressedAgainIsRevealedAgain()
    {
        var module = Module();
        var reveal = module.SetupVoid("reveal", _ => true);
        reveal.SetVoidResult();

        var cut = Render<FlowRevealedMessage>(p => p.Add(x => x.Text, "Refused").Add(x => x.Class, "e").Add(x => x.Sequence, 1));
        cut.WaitForAssertion(() => Assert.Single(reveal.Invocations));

        cut.Render(p => p.Add(x => x.Sequence, 1));
        Assert.Single(reveal.Invocations);

        cut.Render(p => p.Add(x => x.Sequence, 2));
        cut.WaitForAssertion(() => Assert.Equal(2, reveal.Invocations.Count));
    }

    [Fact]
    public void NoMessage_DrawsNothing_AndRevealsNothing()
    {
        var reveal = Module().SetupVoid("reveal", _ => true);

        var cut = Render<FlowRevealedMessage>(p => p.Add(x => x.Class, "e").Add(x => x.Sequence, 0));

        Assert.Empty(cut.Markup.Trim());
        Assert.Empty(reveal.Invocations);
    }
}
