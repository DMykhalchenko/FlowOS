// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace FlowOS.Tests.Architecture.Web;

// D52-X71 (#12339, boards BookedSheetLate / BookedSheetMovedLate): in a row of three keys a long label stands on two lines instead of
// being cut with an ellipsis. A row of one or two keys keeps one line (D52-K19: it spills into the empty cell).
public sealed class DockKeyLabelWrapGuardTests
{
    private static readonly string Root = FindRepoRoot();

    private static readonly string Css = File.ReadAllText(Path.Combine(Root, "src/Web/FlowOS.Web.UI/Components/Shared/ActionRow.razor.css"));

    [Fact]
    public void ALongLabelOfAThreeKeyRow_Wraps()
    {
        var label = Block(@"^\.ar-label");

        Assert.Contains("white-space: normal", label, StringComparison.Ordinal);
        Assert.Contains("text-align: center", label, StringComparison.Ordinal);
    }

    [Fact]
    public void ARowOfOneOrTwoKeys_KeepsOneLine()
        => Assert.Contains("white-space: nowrap", Block(@"^\.ar--two \.ar-label,\s*\.ar--one \.ar-label"), StringComparison.Ordinal);

    // The no-break space after «Скасувати» leaves one place to break, the one the board draws.
    [Theory]
    [InlineData("PublicResource.uk.resx", "Скасувати без\u00a0повернення")]
    [InlineData("PublicResource.resx", "Cancel without\u00a0a\u00a0refund")]
    public void TheNoRefundCancelLabel_BreaksOnlyAfterItsVerb(string file, string expected)
    {
        var value = XDocument.Load(Path.Combine(Root, "src/Web/FlowOS.Web.UI/Resources/Localization", file))
            .Descendants("data")
            .Single(d => (string?)d.Attribute("name") == "Detail.CancelBookingNoRefundKey")
            .Element("value")!.Value;

        Assert.Equal(expected, value);
    }

    private static string Block(string selector)
    {
        var match = Regex.Match(Css, selector + @"\s*\{([^}]*)\}", RegexOptions.Multiline);
        Assert.True(match.Success, $"no rule matching '{selector}' in ActionRow.razor.css");
        return match.Groups[1].Value;
    }

    private static string FindRepoRoot()
    {
        var current = Environment.GetEnvironmentVariable("REPO_ROOT") ?? AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;
            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
