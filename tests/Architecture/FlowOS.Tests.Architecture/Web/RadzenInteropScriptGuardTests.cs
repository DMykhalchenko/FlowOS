namespace FlowOS.Tests.Architecture.Web;

// #6170 — FlowDataGrid (used by FlowEntityPicker/FlowClientPicker, e.g. EventDetail's
// add-participant picker) wraps RadzenDataGrid directly. RadzenDataGrid's own JS interop
// (e.g. OnBlur's `Radzen.clearFocusedHeaderCell`) was never loaded on the page — only its CSS
// theme override (css/radzen-theme.css) was linked — so any interaction that triggered that
// interop threw `JSException: 'Radzen' was undefined`, uncaught, surfaced by Blazor's own
// ErrorBoundary as a full-page "Щось пішло не так" crash. Confirmed live on staging (two
// occurrences, distinct CorrelationIds, same stack: RadzenDataGrid.OnBlur ->
// Radzen.clearFocusedHeaderCell). Source-level, not bUnit: bUnit's JSInterop stub would happily
// answer a call to an interop function the real page never loaded, so a component-render test
// cannot reproduce the collision that hid this — the same reasoning as NoindexMetaGuardTests.
public sealed class RadzenInteropScriptGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static string Read(string relative) => File.ReadAllText(Path.Combine(RepoRoot, relative));

    [Fact]
    public void AppRazor_LoadsRadzenBlazorJs_BeforeTheCircuitStarts()
    {
        var app = Read("src/Web/FlowOS.Web/Components/App.razor");

        var radzenScriptIndex = app.IndexOf("_content/Radzen.Blazor/Radzen.Blazor.js", StringComparison.Ordinal);
        var blazorWebJsIndex = app.IndexOf("_framework/blazor.web.js", StringComparison.Ordinal);

        Assert.True(radzenScriptIndex >= 0, "App.razor must link _content/Radzen.Blazor/Radzen.Blazor.js — RadzenDataGrid's JS interop (e.g. OnBlur) throws 'Radzen was undefined' without it.");
        Assert.True(blazorWebJsIndex >= 0, "App.razor must link _framework/blazor.web.js.");
        Assert.True(radzenScriptIndex < blazorWebJsIndex, "Radzen.Blazor.js must load before blazor.web.js starts the circuit, or an early interop call can still race an unloaded script.");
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
