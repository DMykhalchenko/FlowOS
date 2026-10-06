// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Integrations;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class IcalFeedRendererOnlineTests
{
    private static readonly DateTimeOffset Start = new(2026, 10, 7, 9, 0, 0, TimeSpan.Zero);

    private static ScheduleSlotDto Slot(string format, Guid? hallId = null, string? description = null) =>
        new(Guid.NewGuid(), "Class", Start, Start.AddHours(1), 10, "Published",
            HallId: hallId, Description: description, Format: format);

    [Fact]
    public void OnlineClass_SaysOnline_EvenIfAHallIsStillSet()
    {
        var hallId = Guid.NewGuid();
        var ics = IcalFeedRenderer.Render("Studio", [Slot("Online", hallId)],
            new Dictionary<Guid, string> { [hallId] = "Hall A" });

        Assert.Contains("LOCATION:Online", ics);
        Assert.DoesNotContain("Hall A", ics);
    }

    [Fact]
    public void InPersonClass_KeepsItsHallName()
    {
        var hallId = Guid.NewGuid();
        var ics = IcalFeedRenderer.Render("Studio", [Slot("InPerson", hallId)],
            new Dictionary<Guid, string> { [hallId] = "Hall A" });

        Assert.Contains("LOCATION:Hall A", ics);
    }

    [Fact]
    public void OnlineClass_FeedCarriesNoLinkField()
    {
        var ics = IcalFeedRenderer.Render("Studio", [Slot("Online")], new Dictionary<Guid, string>());

        Assert.DoesNotContain("URL:", ics);
        Assert.DoesNotContain("https://", ics);
    }
}
