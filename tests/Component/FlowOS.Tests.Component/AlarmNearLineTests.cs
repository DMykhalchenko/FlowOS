// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// #10378 (boards MainAlarmNear, ActualAlarmNear) — one quiet line with an amber dot: no plate, no route, no key, no button.
public sealed class AlarmNearLineTests : FlowOSTestContext
{
    [Fact]
    public void TheLine_SaysTheRegion_InUkrainian_AndOffersNothingToPress()
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("uk");
            var cut = Render<AlarmNearLine>(p => p.Add(c => c.Region, "Київської області"));

            var line = cut.Find("[data-testid=alarm-near-line]");
            Assert.Equal("Тривога в частині Київської області · заняття за розкладом", line.TextContent.Trim());
            Assert.Equal("status", line.GetAttribute("role"));
            Assert.Empty(line.QuerySelectorAll("button, a, input"));
            Assert.Single(line.QuerySelectorAll(".aln-dot"));
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    [Fact]
    public void TheLine_HasNoAlertRole_ItIsQuiet()
    {
        var cut = Render<AlarmNearLine>(p => p.Add(c => c.Region, "Києва"));

        Assert.NotEqual("alert", cut.Find("[data-testid=alarm-near-line]").GetAttribute("role"));
        Assert.Contains("Києва", cut.Markup);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void TheLine_OverTheSchedule_CarriesTheScheduleInset_TheOneUnderActualDoesNot(bool schedule, bool inset)
    {
        var cut = Render<AlarmNearLine>(p => p.Add(c => c.Region, "Києва").Add(c => c.Schedule, schedule));

        Assert.Equal(inset, cut.Find("[data-testid=alarm-near-line]").ClassList.Contains("aln--schedule"));
    }
}
