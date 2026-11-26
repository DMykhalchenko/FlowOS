// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// #7170 — the time a person set must survive picking or changing the date.
public sealed class EventTimingFieldsTests : FlowOSTestContext
{
    [Fact]
    public void ChangingTheDate_KeepsTheTimeAlreadyChosen()
    {
        string? start = "2026-10-12T14:30";
        var cut = Render<EventTimingFields>(p => p
            .Add(c => c.Start, start)
            .Add(c => c.StartChanged, EventCallback.Factory.Create<string?>(this, v => start = v)));

        cut.Find(".etf .dtf-trigger").Click();
        var day = cut.FindAll(".dtf-day").First(c => c.TextContent.Trim() == "20" && !c.ClassList.Contains("dtf-day--other"));
        day.Click();

        Assert.EndsWith("T14:30", start);
    }

    [Fact]
    public void PickingTheDateAfterTheTime_KeepsTheTime()
    {
        string? start = null;
        var cut = Render<EventTimingFields>(p => p
            .Add(c => c.Start, start)
            .Add(c => c.StartChanged, EventCallback.Factory.Create<string?>(this, v => start = v)));

        cut.Find(".ftf-trigger").Click();
        cut.FindAll(".ftf-period")[2].Click();
        cut.FindAll(".ftf-chip").First(c => c.TextContent.Trim() == "17:30").Click();
        cut.Find(".ftf-done").Click();
        cut.Find(".etf .dtf-trigger").Click();
        cut.FindAll(".dtf-day").First(c => c.TextContent.Trim() == "20" && !c.ClassList.Contains("dtf-day--other")).Click();

        Assert.NotNull(start);
        Assert.EndsWith("T17:30", start);
    }
}
