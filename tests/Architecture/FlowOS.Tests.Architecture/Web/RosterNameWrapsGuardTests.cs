// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #13010: a nickname with no space overflowed its column in a class's roster and lay over the payment text. The name is a flex line, so its text is an anonymous flex item that can shrink
/// only when the break opportunities count for its min-content width: <c>overflow-wrap: anywhere</c> does, <c>break-word</c> does not.
/// </summary>
public sealed class RosterNameWrapsGuardTests
{
    [Fact]
    public void TheRosterName_BreaksInsideItsColumn()
    {
        var css = File.ReadAllText(Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Shared", "EventOwnerView.razor.css"));

        var rule = Regex.Match(css, @"(?m)^\.eov-name\s*\{(?<body>[^}]*)\}");

        Assert.True(rule.Success, ".eov-name rule not found in EventOwnerView.razor.css");
        Assert.Matches(@"overflow-wrap:\s*anywhere;", rule.Groups["body"].Value);
    }

    private static string FindRepoRoot()
    {
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
