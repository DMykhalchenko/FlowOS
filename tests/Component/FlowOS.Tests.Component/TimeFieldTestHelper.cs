using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;

namespace FlowOS.Tests.Component;

// FlowTimeField is a trigger that opens an hour grid then a minute grid (#6827). A test that needs a
// time set walks the same taps a person does. Every lookup is re-resolved from the trigger's id after
// each click: the grids re-render on every pick, so a held element is stale by the next line.
internal static class TimeFieldTestHelper
{
    // The minute must be on the grid (a multiple of 5, or of MinuteStep); a fine minute is set with Nudge.
    public static void PickTime(IRenderedComponent<IComponent> cut, string triggerId, string hour, string minute)
    {
        cut.Find($"#{triggerId}").Click();
        Cell(cut, triggerId, hour).Click();
        Cell(cut, triggerId, minute).Click();
    }

    public static void PickHour(IRenderedComponent<IComponent> cut, string triggerId, string hour)
    {
        cut.Find($"#{triggerId}").Click();
        Cell(cut, triggerId, hour).Click();
    }

    public static IElement Cell(IRenderedComponent<IComponent> cut, string triggerId, string text)
        => Cells(cut, triggerId).First(c => c.TextContent == text);

    public static IReadOnlyList<IElement> Cells(IRenderedComponent<IComponent> cut, string triggerId)
        => cut.Find($"#{triggerId}").ParentElement!.QuerySelectorAll(".ftf-cell").ToList();
}
