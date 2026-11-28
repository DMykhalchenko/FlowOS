using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #11653 — a sheet that puts its keys over the dock (<c>Dock.EnterOver</c>) and draws a <c>FlowSheet</c> of its own has NO key from 768 px up
/// unless it draws <c>FlowPanelActions</c>: the shared dock is not drawn there. Eight sheets of «Потребує дії» shipped that way — a host on a
/// desktop could not accept a payment from the row — while every phone check passed. The trap was written down (#9482) and still repeated, so the
/// source is held to it.
/// </summary>
public sealed class SheetPanelFootGuardTests
{
    private static readonly string Components = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components");

    private static readonly Regex Comment = new(@"@\*.*?\*@", RegexOptions.Singleline | RegexOptions.Compiled);

    // Sheets not yet checked at desktop width. The list only shrinks: a line leaves it when its sheet draws the foot or is shown not to need one.
    private static readonly string[] NotYetChecked =
    [
        "EventWizardChoiceSheet.razor",
        "ImportSchedulePage.razor",
        "FlowUpload.razor",
        "TeachInstagramSheet.razor",
        "SecurityPhoneChangeSheet.razor",
        "PersonalInfoSettingsBody.razor",
        "MessengerSettingsBody.razor",
        "SecurityPasswordSheet.razor",
        "SecurityEmailChangeSheet.razor",
        "IntegrationsSettingsBody.razor",
        "AlarmSourceSettingsBody.razor",
        "TeachZoomSheet.razor",
    ];

    private static List<string> SheetsWithoutAFoot() =>
        Directory.EnumerateFiles(Components, "*.razor", SearchOption.AllDirectories)
            .Where(file =>
            {
                var source = Comment.Replace(File.ReadAllText(file), string.Empty);
                return source.Contains("Dock.EnterOver(", StringComparison.Ordinal)
                    && source.Contains("<FlowSheet", StringComparison.Ordinal)
                    && !source.Contains("<FlowPanelActions", StringComparison.Ordinal);
            })
            .Select(file => Path.GetFileName(file))
            .Order(StringComparer.Ordinal)
            .ToList();

    [Fact]
    public void ASheetThatPutsItsKeysOverTheDock_DrawsThemAtDesktopWidthToo()
    {
        Assert.Equal(NotYetChecked.Order(StringComparer.Ordinal), SheetsWithoutAFoot());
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
            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }
        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
