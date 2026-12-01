using FlowOS.Web.Components.Shared;
using Bunit;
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

    // D29-E1 / D29-K10 (#7507) — the titled variant: title, one line, the numbered ways in the order given, the one action; no circle.
    private IRenderedComponent<FlowEmptyState> Titled(Action<ComponentParameterCollectionBuilder<FlowEmptyState>>? more = null) => Render<FlowEmptyState>(ps =>
    {
        ps.Add(p => p.Title, "Учнів ще немає")
            .Add(p => p.Message, "Тут будуть люди, які ходять саме до вас.")
            .Add(p => p.Steps, (IReadOnlyList<string>)new[] { "Записалися на ваше заняття", "Прийняли ваше запрошення", "Прийшли на ваше заняття в студії" })
            .Add(p => p.ActionText, "Запросити учня")
            .Add(p => p.ActionHref, "/practitioner/students");
        more?.Invoke(ps);
    });

    [Fact]
    public void Titled_RendersTitleThenMessageThenTheNumberedSteps_ThenTheOneAction_InThatOrder()
    {
        var cut = Titled();

        var order = cut.Find(".fes").Children.Select(c => c.ClassName ?? string.Empty).ToArray();
        Assert.Equal(["fes-title", "fes-msg", "fes-steps", "fes-action"], order);
        Assert.Equal("H2", cut.Find(".fes-title").TagName);
        Assert.Equal("Учнів ще немає", cut.Find(".fes-title").TextContent.Trim());
        Assert.Equal(["Записалися на ваше заняття", "Прийняли ваше запрошення", "Прийшли на ваше заняття в студії"], cut.FindAll("ol.fes-steps > li.fes-step").Select(li => li.TextContent.Trim()));
        Assert.Single(cut.FindAll(".fes-action"));
        Assert.Contains("fes--titled", cut.Find(".fes").ClassName);
    }

    [Fact]
    public void Titled_DrawsNoCircle_NeitherTheSignNorTheIcon()
    {
        var cut = Titled(ps => ps.Add(p => p.Sign, "+").Add(p => p.Icon, "info"));

        Assert.Empty(cut.FindAll(".fes-icon"));
        Assert.Empty(cut.FindComponents<FlowIcon>());
    }

    [Fact]
    public void Titled_HasAtMostOneAction_EvenWhenALinkAndACallbackAreBothGiven()
    {
        var cut = Titled(ps => ps.Add(p => p.OnAction, EventCallback.Factory.Create(this, () => { })));

        Assert.Single(cut.FindAll(".fes-action"));
        Assert.Equal("A", cut.Find(".fes-action").TagName);
    }

    [Fact]
    public void Titled_WithNoAction_DrawsNone_AndWithNoSteps_DrawsNoList()
    {
        var cut = Render<FlowEmptyState>(ps => ps.Add(p => p.Title, "Розмов ще немає").Add(p => p.Message, "Розмова зʼявиться тут."));

        Assert.Empty(cut.FindAll(".fes-action"));
        Assert.Empty(cut.FindAll(".fes-steps"));
        Assert.Equal(["fes-title", "fes-msg"], cut.Find(".fes").Children.Select(c => c.ClassName ?? string.Empty).ToArray());
    }

    // The control: without a Title the component is the plain centred one, steps or not — they have nowhere to stand in the circle layout.
    [Fact]
    public void WithoutATitle_TheStepsAreIgnored_AndThePlainVariantIsDrawn()
    {
        var cut = Render<FlowEmptyState>(ps => ps
            .Add(p => p.Message, "Нічого немає")
            .Add(p => p.Steps, (IReadOnlyList<string>)new[] { "один", "два" }));

        Assert.Empty(cut.FindAll(".fes-steps"));
        Assert.Empty(cut.FindAll(".fes-title"));
        Assert.DoesNotContain("fes--titled", cut.Find(".fes").ClassName);
        cut.FindComponent<FlowIcon>();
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
