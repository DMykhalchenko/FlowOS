// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #10175 (board EventStudentUnpaid, design chat 2026-11-12) — on the booked panel the teacher's name «В’ячеслава Михайлюк» was cut to «В’ячеслава …» beside the «Написати» pill.
// The full name stands beside the pill and goes on a second line when it does not fit; the pill keeps its full width.
// CSS-source guard: the measurement is live at 390 px (staging, both themes); this stops the ellipsis coming back.
public sealed class EventDetailBookedNameCssGuardTests
{
    [Fact]
    public void TheTeacherName_WrapsOnASecondLine_NeverCutWithAnEllipsis()
    {
        var css = ReadCss("src", "Web", "FlowOS.Web.UI", "Components", "Shared", "EventStudentView.razor.css");

        var name = Rule(css, @"\n\.esv-row-name\s*\{");

        Assert.DoesNotContain("text-overflow", name);
        Assert.DoesNotContain("white-space: nowrap", name);
        Assert.Contains("overflow-wrap: break-word", name);
    }

    [Fact]
    public void TheRowActionPill_KeepsItsFullWidth()
    {
        var css = ReadCss("src", "Web", "FlowOS.Web.UI", "Components", "Shared", "EventStudentView.razor.css");

        var pill = Rule(css, @"\n\.esv-route\s*\{");

        Assert.Contains("flex-shrink: 0", pill);
        Assert.Contains("min-height: 44px", pill);
    }

    private static string Rule(string css, string selectorPattern)
    {
        var m = Regex.Match(css, selectorPattern + @"(?<body>[^}]*)\}");
        Assert.True(m.Success, $"CSS rule '{selectorPattern}' not found");
        return m.Groups["body"].Value;
    }

    private static string ReadCss(params string[] path)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        return Regex.Replace(File.ReadAllText(Path.Combine([dir!, .. path])), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
    }
}
