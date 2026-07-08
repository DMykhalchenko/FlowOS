using Xunit;

namespace FlowOS.Tests.Component;

// #1976 — forms canon-alignment: migrated form surfaces must use the canon line-field (FlowLineField),
// never the pre-canon boxed FlowField/FlowInput pair. One InlineData row per completed slice — extend as
// slices land so a regression back to boxed inputs is caught at the source without a browser.
public sealed class FormsCanonGuardTests
{
    [Theory]
    // Slice B (#2194) — Practitioner create trio.
    [InlineData("src/Web/FlowOS.Web/Components/Pages/Practitioner/CreateHallPage.razor")]
    [InlineData("src/Web/FlowOS.Web/Components/Pages/Practitioner/CreateStudioInstructorPage.razor")]
    [InlineData("src/Web/FlowOS.Web/Components/Pages/Practitioner/InviteCollaborationPage.razor")]
    // Slice C (#2195) — CRM create + detail. ClientListPage keeps its compact toolbar-search FlowInput
    // (a filter surface, deprioritised by the audit), so it is intentionally not guarded here.
    [InlineData("src/Web/FlowOS.Web/Components/Pages/Admin/Crm/CreateClientPage.razor")]
    [InlineData("src/Web/FlowOS.Web/Components/Pages/Admin/Crm/ClientDetailPage.razor")]
    // Slice G (#2199) — Notifications compose (the FlowSelect channel/template pickers stay — desktop
    // washi listbox is #2203; the guard only forbids the boxed FlowField/FlowInput pair).
    [InlineData("src/Web/FlowOS.Web/Components/Pages/Admin/Notifications/NotificationsPage.razor")]
    // Slice F (#2198) — Content (Admin + ContentHub). Multiline block bodies use FlowTextarea (#2202)
    // via ContentBlockEditor; the ContentHub bespoke ch-editor-shell is kept (FlowCreatePanel re-wrap is
    // a separate structural follow-up).
    [InlineData("src/Web/FlowOS.Web/Components/Pages/Admin/Content/CreateContentPage.razor")]
    [InlineData("src/Web/FlowOS.Web/Components/Pages/Admin/Content/EditContentPage.razor")]
    [InlineData("src/Web/FlowOS.Web/Components/Pages/Practitioner/ContentHub/CreatePlatformContentPage.razor")]
    [InlineData("src/Web/FlowOS.Web/Components/Pages/Practitioner/ContentHub/EditPlatformContentPage.razor")]
    public void MigratedForm_UsesFlowLineField_NotBoxedFlowFieldOrInput(string relativePath)
    {
        var content = File.ReadAllText(Path.Combine(FindRepoRoot(), relativePath));

        Assert.Contains("<FlowLineField", content);
        Assert.DoesNotContain("<FlowField", content);
        Assert.DoesNotContain("<FlowInput", content);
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
