using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// #2900 — the shared empty/error primitives. Every empty carries the §4 line-icon + message + AT MOST one
// action; every error carries a retry that actually invokes its callback. The point of the task is that no
// surface strands a message over a void or shows an error with no recourse — these pin exactly that.
public sealed class FlowEmptyErrorStateTests : FlowOSTestContext
{
    [Fact]
    public void EmptyState_RendersIconAndMessage_AndNoActionWhenNoneGiven()
    {
        var cut = Render<FlowEmptyState>(ps => ps.Add(p => p.Message, "Нічого немає"));

        Assert.Contains("Нічого немає", cut.Markup);
        cut.FindComponent<FlowIcon>();               // §4 line-icon is present, not text-only
        Assert.Empty(cut.FindAll(".fes-action"));    // no action given → none rendered
    }

    [Fact]
    public void EmptyState_WithSign_DrawsTheSignInTheCircleInsteadOfTheIcon()
    {
        var cut = Render<FlowEmptyState>(ps => ps
            .Add(p => p.Message, "Усе прочитано")
            .Add(p => p.Sign, "✓"));

        Assert.Equal("✓", cut.Find(".fes-icon").TextContent.Trim());
        Assert.Empty(cut.FindComponents<FlowIcon>());
        Assert.Empty(cut.FindAll(".fes-action"));
    }

    [Fact]
    public void EmptyState_RendersTheOneAction_AsAButtonThatFires()
    {
        var clicked = false;
        var cut = Render<FlowEmptyState>(ps => ps
            .Add(p => p.Message, "m")
            .Add(p => p.ActionText, "Зробити")
            .Add(p => p.OnAction, EventCallback.Factory.Create(this, () => clicked = true)));

        var action = cut.Find(".fes-action");
        Assert.Equal("Зробити", action.TextContent.Trim());
        action.Click();
        Assert.True(clicked);
    }

    [Fact]
    public void EmptyState_WithActionHref_RendersALink_NotAButton()
    {
        var cut = Render<FlowEmptyState>(ps => ps
            .Add(p => p.Message, "m")
            .Add(p => p.ActionText, "Досліджуй")
            .Add(p => p.ActionHref, "/me/feed"));

        var action = cut.Find("a.fes-action");
        Assert.Equal("/me/feed", action.GetAttribute("href"));
    }

    [Fact]
    public void ErrorState_RendersTitleAndBody_AndRetryThatFires()
    {
        var retried = false;
        var cut = Render<FlowErrorState>(ps => ps
            .Add(p => p.Title, "Помилка")
            .Add(p => p.Body, "Спробуйте ще")
            .Add(p => p.RetryText, "Повторити")
            .Add(p => p.OnRetry, EventCallback.Factory.Create(this, () => retried = true)));

        Assert.Contains("Помилка", cut.Markup);
        Assert.Contains("Спробуйте ще", cut.Markup);
        cut.Find(".fer-retry").Click();
        Assert.True(retried);
    }

    [Fact]
    public void ErrorState_WithoutRetryCallback_RendersNoRetry()
    {
        var cut = Render<FlowErrorState>(ps => ps.Add(p => p.Title, "t"));

        Assert.Empty(cut.FindAll(".fer-retry"));
    }
}
