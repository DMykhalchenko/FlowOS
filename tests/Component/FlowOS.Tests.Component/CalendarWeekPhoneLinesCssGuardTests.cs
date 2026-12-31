using System.Text.RegularExpressions;

namespace FlowOS.Tests.Component;

// Owner 2026-10-22 (1.5; board Calendar): in the phone week the rows of a day are separated by spacing alone and the single rule is under the day header. The line each row drew under itself
// (.fcal-week-item::after, the perspective line that turns take-green at the scrollport centre) belongs to the desktop's old week and is not drawn on the phone. A style, so a style test:
// the rule names it, inside the phone block.
public sealed partial class CalendarWeekPhoneLinesCssGuardTests
{
    [GeneratedRegex(@"\.fcal-shell--phone \.fcal-week-item::after\s*\{[^}]*display:\s*none", RegexOptions.Singleline)]
    private static partial Regex PhoneRowLineOff();

    [Fact]
    public void ThePhoneWeek_DrawsNoLineUnderItsRows()
    {
        var css = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowCalendar.razor.css"));

        Assert.Matches(PhoneRowLineOff(), css);
    }

    [Fact]
    public void TheGuard_CanSayNo_TheRowLineItSwitchesOffExists()
    {
        // The control: the line is really drawn by .fcal-week-item::after outside the phone rule, and the pattern does not match a rule that leaves it on.
        var css = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowCalendar.razor.css"));

        Assert.Matches(@"\.fcal-week-item::after\s*\{[^}]*height:\s*1px", css);
        Assert.DoesNotMatch(PhoneRowLineOff(), ".fcal-shell--phone .fcal-week-item::after { opacity: .5; }");
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
