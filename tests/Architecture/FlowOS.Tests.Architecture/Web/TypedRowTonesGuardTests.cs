// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #10143 — the terracotta of the boards. Inbox, Actual and ActualMovedPending draw an urgent mark and the label «перенесено» in rgb(156, 70, 48), which is <c>--key-rose</c>
/// (the token the alarm already uses); the screens drew them in <c>--ouchre-ink</c>, the amber of a pause. Three rules hold the colour: the class row's moved state, the
/// «Події» mark and the «Потребує дії» disc. The amber stays where the boards draw a pause.
/// </summary>
public sealed class TypedRowTonesGuardTests
{
    private static readonly string Web = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");

    [Theory]
    [InlineData("Components/Shared/FlowClassRow.razor.css", @"\.cr-s--movedpending\s*\{\s*color:\s*var\(--key-rose\);")]
    [InlineData("Components/Shared/FlowClassRow.razor.css", @"\.cr-s--paused\s*\{\s*color:\s*var\(--ouchre-ink\);")]
    [InlineData("Components/Pages/Notifications/NotificationsPage.razor.css", @"\.mn-mark--urgent\s*\{\s*color:\s*var\(--key-rose\);")]
    [InlineData("Components/Shared/NeedsActionBlock.razor.css", @"\.na-disc--urgent\s*\{\s*color:\s*var\(--key-rose\);")]
    [InlineData("Components/Pages/Notifications/NotificationsPage.razor.css", @"\.mn-mark--neutral\s*\{\s*color:\s*var\(--sumi-2\);")]
    [InlineData("Components/Shared/NeedsActionBlock.razor.css", @"\.na-disc--neutral\s*\{\s*color:\s*var\(--sumi-2\);")]
    public void TheTerracottaRule_IsHeld(string file, string pattern)
    {
        var css = File.ReadAllText(WebSources.Resolve(Path.Combine(Web, file)));

        Assert.Matches(pattern, css);
    }

    [Fact]
    public void AMovedClassAndAPausedClass_DoNotShareARule()
    {
        var css = File.ReadAllText(WebSources.Resolve(Path.Combine(Web, "Components/Shared/FlowClassRow.razor.css")));

        Assert.DoesNotMatch(new Regex(@"\.cr-s--paused\s*,\s*\.cr-s--movedpending"), css);
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;

        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;

            current = Directory.GetParent(current)?.FullName;
        }

        throw new InvalidOperationException("Could not locate the repository root (FlowOS.sln).");
    }
}
