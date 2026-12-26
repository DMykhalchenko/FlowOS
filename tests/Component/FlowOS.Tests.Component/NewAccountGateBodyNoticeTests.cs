using FlowOS.Web.Components.Shared.Settings;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-391 — signing up is the acceptance: one sentence on the name step (board SignUpName), no checkbox.
public sealed class NewAccountGateBodyNoticeTests : FlowOSTestContext
{
    [Fact]
    public void TheNameStep_SaysWhatTeachersWillSee_AndAsksNothing()
    {
        var cut = Render<NewAccountGateBody>();

        var notice = cut.Find("[data-notice=teachers-see]");
        Assert.Equal("Teachers you book with will see your phone and e-mail; you can change this in settings.", notice.TextContent.Trim());
        Assert.Empty(cut.FindAll("input[type=checkbox]"));
        Assert.Equal(["/terms", "/privacy"], cut.FindAll(".gate-consent a").Select(a => a.GetAttribute("href")));
    }

    // #13550 (board SignUpName, D32-A6): the name and an optional surname, the proved number, no e-mail.
    [Fact]
    public void TheNameStep_AsksForTheNameOnly_AndShowsTheProvedNumber()
    {
        var cut = Render<NewAccountGateBody>(p => p.Add(g => g.PhoneMasked, "+380 67 ••• 12 45"));

        Assert.Equal(["DisplayName", "LastName"], cut.FindAll("form#np input").Select(i => i.GetAttribute("name")));
        Assert.Contains("+380 67 ••• 12 45", cut.Find("[data-testid=gate-phone]").TextContent);
        Assert.Contains("confirmed", cut.Find("[data-testid=gate-phone]").TextContent);
    }

    [Fact]
    public void WithoutAProvedNumber_NoPhoneLineIsDrawn()
    {
        var cut = Render<NewAccountGateBody>();

        Assert.Empty(cut.FindAll("[data-testid=gate-phone]"));
    }
}
