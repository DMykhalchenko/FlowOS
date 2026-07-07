using FlowOS.Web.Components.Shared;

namespace FlowOS.Tests.Component;

public sealed class CreateMenuTests : FlowOSTestContext
{
    [Fact]
    public void Trigger_OpensSheet_WithHintAndOptions_ThenScrimCloses()
    {
        var cut = Render<CreateMenu>(p => p
            .Add(x => x.TriggerTitle, "Додати подію")
            .Add(x => x.Hint, "Що створюємо?")
            .AddChildContent<AssistRow>(a => a
                .Add(r => r.Title, "Заняття")
                .Add(r => r.Href, "/admin/schedule/new")));

        // Closed initially — only the trigger, no sheet, options not rendered.
        Assert.Empty(cut.FindAll(".cm-sheet"));
        Assert.Empty(cut.FindAll("a.asr"));

        // Open via the trigger AssistRow (a button because OnClick is set).
        cut.Find("button.asr").Click();
        Assert.Single(cut.FindAll(".cm-sheet"));
        Assert.Equal("Що створюємо?", cut.Find(".cm-hint").TextContent);
        Assert.Contains("Заняття", cut.Find(".cm-options").TextContent);

        // Scrim click closes.
        cut.Find(".cm-scrim").Click();
        Assert.Empty(cut.FindAll(".cm-sheet"));
    }
}
