// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #13003, board DeskMyStudents: from 1024 px «Мій учень» is a right-hand panel of 520 px at 1440 beside the list, with the sheet's surface and a 28 px corner. The numbers are the board's;
// the claim itself is measured live, this stops the rules being dropped or the dead 640 cap coming back.
public sealed class TeacherStudentCardPanelCssGuardTests
{
    [Fact]
    public void TheCard_IsTheBoardsPanel_FromTheDesktopWidth()
    {
        var css = Strip(File.ReadAllText(Path.Combine(Root(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Practitioner", "TeacherStudentCardPage.razor.css")));

        Assert.Matches(@"\.tcs\s*\{[^}]*grid-template-columns:\s*minmax\(0,\s*1fr\)\s*clamp\(380px,\s*calc\(100vw\s*-\s*920px\),\s*520px\)", css);
        Assert.Matches(@"\.tc\s*\{[^}]*border-radius:\s*28px;[^}]*background:\s*var\(--sheet-grad\);[^}]*box-shadow:\s*var\(--shadow-md\)", css);
        Assert.DoesNotMatch(@"\.tc\s*\{[^}]*max-width:\s*640px", css);
        // #13036 (owner 16.12, «розтягувати»), #13035 — the list takes all the panel leaves: 760 at 1440, more on a wider screen, never a cap that strands it mid-screen.
        Assert.Matches(@"\.tcs\s+::deep\s+\.ts--beside\s*\{[^}]*width:\s*100%;[^}]*margin:\s*0;", css);
        Assert.DoesNotMatch(@"\.ts--beside\s*\{[^}]*max-width", css);
        Assert.Matches(@"\.tcs\s*\{[^}]*padding:\s*0\s+12px\s+12px\s+4px", css);
    }

    private static string Strip(string css) => Regex.Replace(css, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

    private static string Root()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return dir!;
    }
}
