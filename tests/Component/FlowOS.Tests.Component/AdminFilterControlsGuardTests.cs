namespace FlowOS.Tests.Component;

// Guard for #937: the admin list filter dropdowns must use the washi FlowSelect component, not a raw
// native <select> (which renders an unstyled box on desktop and a wheel picker on iOS, breaking the
// washi contract). FlowSelect and a raw <select class="flow-select"> render identical markup, so this
// asserts the .razor source uses the component rather than the native element.
public sealed class AdminFilterControlsGuardTests
{
    [Theory]
    [InlineData("src/Web/FlowOS.Web/Components/Pages/Admin/Payments/PaymentListPage.razor")]
    [InlineData("src/Web/FlowOS.Web/Components/Pages/Admin/Notifications/NotificationsPage.razor")]
    public void FilterDropdown_UsesFlowSelect_NotRawNativeSelect(string relativePath)
    {
        var content = File.ReadAllText(Path.Combine(FindRepoRoot(), relativePath));

        Assert.Contains("<FlowSelect", content);
        Assert.DoesNotContain("<select", content);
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
