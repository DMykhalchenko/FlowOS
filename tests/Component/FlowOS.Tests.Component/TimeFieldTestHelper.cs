using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;

namespace FlowOS.Tests.Component;

// FlowTimeField is a trigger that opens the 15-minute chips (D47-P3, #10828 layer 3d-1). A test that needs a time set walks the same taps a person does:
// open, the part of the day, the chip, «Готово». Every lookup is re-resolved from the trigger's id after each click: the sheet re-renders on every pick, so a
// held element is stale by the next line.
internal static class TimeFieldTestHelper
{
    // The time must be a chip of the field's step; a time between the chips is typed (FlowTimeFieldTests).
    public static void PickTime(IRenderedComponent<IComponent> cut, string triggerId, string hour, string minute)
    {
        cut.Find($"#{triggerId}").Click();
        Choose(cut, triggerId, $"{hour}:{minute}");
        Done(cut, triggerId);
    }

    // The hour, on the hour.
    public static void PickHour(IRenderedComponent<IComponent> cut, string triggerId, string hour)
        => PickTime(cut, triggerId, hour, "00");

    // The chip is reached through the tab of its part of the day when the sheet did not open on it.
    public static void Choose(IRenderedComponent<IComponent> cut, string triggerId, string time)
    {
        if (Chips(cut, triggerId).Any(c => c.TextContent == time))
        {
            Chip(cut, triggerId, time).Click();
            return;
        }

        var tabs = Root(cut, triggerId).QuerySelectorAll(".ftf-period").Count();
        for (var i = 0; i < tabs; i++)
        {
            Root(cut, triggerId).QuerySelectorAll(".ftf-period").ElementAt(i).Click();
            if (Chips(cut, triggerId).Any(c => c.TextContent == time))
            {
                Chip(cut, triggerId, time).Click();
                return;
            }
        }

        throw new InvalidOperationException($"no chip «{time}» under any part of the day");
    }

    public static void Done(IRenderedComponent<IComponent> cut, string triggerId)
        => Root(cut, triggerId).QuerySelector(".ftf-done")!.Click();

    public static IElement Chip(IRenderedComponent<IComponent> cut, string triggerId, string text)
        => Chips(cut, triggerId).First(c => c.TextContent == text);

    public static IReadOnlyList<IElement> Chips(IRenderedComponent<IComponent> cut, string triggerId)
        => Root(cut, triggerId).QuerySelectorAll(".ftf-chip").ToList();

    private static IElement Root(IRenderedComponent<IComponent> cut, string triggerId)
        => cut.Find($"#{triggerId}").ParentElement!;
}
