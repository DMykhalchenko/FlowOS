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
    }
}
