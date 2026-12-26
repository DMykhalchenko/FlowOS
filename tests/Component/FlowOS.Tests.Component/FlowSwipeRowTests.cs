using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace FlowOS.Tests.Component;

public sealed class FlowSwipeRowTests : FlowOSTestContext
{
    private static FlowSwipeKey Key(string label, FlowSwipeTone tone = FlowSwipeTone.Positive, EventCallback? onClick = null) =>
        new(label, tone, onClick ?? default);

    private IRenderedComponent<FlowSwipeRow> Render(params FlowSwipeKey[] keys) =>
        Render<FlowSwipeRow>(p => p.Add(x => x.Keys, keys).AddChildContent("<span class=\"face\">row</span>"));

    // D39-R2: without the gesture the keys are closed and hidden, so the row carries its own way to them.
    [Fact]
    public void ARowWithKeys_HasTheActionsButton_AndAPlainRowDoesNot()
    {
        Assert.Equal("Actions", Render(Key("Прочитано")).Find("button[data-fsr-more]").TextContent.Trim());
        Assert.Empty(Render().FindAll("button[data-fsr-more]"));
    }

    [Fact]
    public void WithoutKeys_ItIsAPlainRow()
    {
        var cut = Render();

        Assert.Empty(cut.FindAll(".fsr-keys"));
        Assert.Equal("row", cut.Find(".fsr-face .face").TextContent);
    }

    [Fact]
    public void TheKeysAreAGroupOfButtons_PositiveFirst_AtMostTwo()
    {
        var cut = Render(Key("Оплатити"), Key("Скасувати запис", FlowSwipeTone.Destructive), Key("Third"));

        var keys = cut.FindAll(".fsr-key");
        Assert.Equal(["Оплатити", "Скасувати запис"], keys.Select(k => k.TextContent));
        Assert.Contains("fsr-key--take", keys[0].ClassName);
        Assert.Contains("fsr-key--ouchre", keys[1].ClassName);
        Assert.Equal("Actions", cut.Find(".fsr-keys").GetAttribute("aria-label"));
    }

    [Fact]
    public void PressingAKey_RunsItsAction()
    {
        var pressed = 0;
        var cut = Render(Key("Прочитано", onClick: EventCallback.Factory.Create(this, () => pressed++)));

        cut.Find(".fsr-key").Click();

        Assert.Equal(1, pressed);
    }
}
