// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Feedback;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Support;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #13942 — the form as the app draws it: there is nothing to post to, so the body sends the report and says what came of it. The web's native form is MeFeedbackPageTests'.
public sealed class MeFeedbackBodyTests : FlowOSTestContext
{
    private readonly List<FeedbackDraft> _sent = [];

    [Fact]
    public void TheForm_PostsNowhere_AndCarriesNoHiddenFields()
    {
        var cut = Draw("/me/feedback");

        Assert.Null(cut.Find("form").GetAttribute("action"));
        Assert.Empty(cut.FindAll("input[type=hidden]"));
    }

    [Fact]
    public async Task WhatWasPickedAndWritten_IsSent_AndTheNumberIsShown()
    {
        var space = Guid.NewGuid();
        var cut = Draw($"/me/feedback?screen=Pay&space={space}&spaceName=Yoga");
        cut.Find("input[value=Idea]").Change("Idea");
        cut.Find("textarea").Input("  Words ");
        cut.Find("input[name=handOver]").Change(true);

        await PressAsync(cut);

        Assert.Equal(new FeedbackDraft(FeedbackKind.Idea, "Words", "Pay", space, HandOver: true), Assert.Single(_sent));
        Assert.Contains("F-2041", cut.Find(".mf-facts").TextContent, StringComparison.Ordinal);
        Assert.Contains("Yoga", cut.Find(".mf-done-body").TextContent, StringComparison.Ordinal);
        Assert.Equal("arrow-right", Key.IconName);
    }

    [Fact]
    public async Task WithNothingPicked_ItIsABug_AndIsHandedToNobody()
    {
        var cut = Draw("/me/feedback");
        cut.Find("textarea").Input("Words");

        await PressAsync(cut);

        Assert.Equal(new FeedbackDraft(FeedbackKind.Bug, "Words"), Assert.Single(_sent));
        Assert.DoesNotContain("handed", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ABlankMessage_IsNotSent_AndTheFieldSaysSo()
    {
        var cut = Draw("/me/feedback");
        cut.Find("textarea").Input("   ");

        await PressAsync(cut);

        Assert.Empty(_sent);
        Assert.NotNull(cut.Find("#mf-message-err"));
        JSInterop.VerifyFocusAsyncInvoke();
    }

    [Fact]
    public async Task TheWordsOfABlankMessage_GoWhenItIsWritten_AndComeBackOnlyOnASend()
    {
        var cut = Draw("/me/feedback");
        await PressAsync(cut);

        cut.Find("textarea").Input(" ");
        Assert.NotNull(cut.Find("#mf-message-err"));

        cut.Find("textarea").Input("W");
        Assert.Empty(cut.FindAll("#mf-message-err"));

        cut.Find("textarea").Input("");
        Assert.Empty(cut.FindAll("#mf-message-err"));
        await PressAsync(cut);
        Assert.NotNull(cut.Find("#mf-message-err"));
    }

    [Fact]
    public async Task AFailedSend_KeepsTheForm_AndTheRetrySendsTheSameWords()
    {
        var fails = true;
        var cut = Draw("/me/feedback", draft =>
        {
            _sent.Add(draft);
            return fails ? throw new HttpRequestException("no network") : Task.FromResult(new FeedbackReceipt(7, null));
        });
        cut.Find("textarea").Input("Words");
        await PressAsync(cut);

        Assert.NotNull(cut.Find("textarea"));
        fails = false;
        await cut.Find(".fge-retry").ClickAsync(new());

        Assert.Equal(["Words", "Words"], _sent.Select(d => d.Message));
        Assert.Contains("F-7", cut.Find(".mf-facts").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFailureTheAppDealtWith_IsNotSaidByTheForm()
    {
        var cut = Draw("/me/feedback", _ => throw new HttpRequestException("signed out"), _ => true);
        cut.Find("textarea").Input("Words");

        await PressAsync(cut);

        Assert.Empty(cut.FindAll(".fge"));
    }

    private DockKey Key => Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!);

    private Task PressAsync(IRenderedComponent<CascadingValue<ScreenFailure>> cut) => cut.InvokeAsync(() => Key.OnClick.InvokeAsync());

    private IRenderedComponent<CascadingValue<ScreenFailure>> Draw(string address, Func<FeedbackDraft, Task<FeedbackReceipt>>? send = null, ScreenFailure? onFailure = null)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo($"http://localhost{address}");
        return Render<CascadingValue<ScreenFailure>>(p => p
            .Add(c => c.Value, onFailure ?? (_ => false))
            .AddChildContent<MeFeedbackBody>(b => b.Add(c => c.Send, send ?? (draft =>
            {
                _sent.Add(draft);
                return Task.FromResult(new FeedbackReceipt(2041, "7f3a91c2d4e5f60718293a4b5c6d7e8f"));
            }))));
    }
}
