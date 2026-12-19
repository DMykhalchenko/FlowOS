namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guard for #839 (brief TRC-UI-FORMS-FIX-001 §1 + §3): the washi form-layout rules and the
/// FlowButton icon-centering rule must exist in app.css. Without them, admin forms revert to
/// full-bleed inputs (Bootstrap-like) and FlowButton icons fall to the text baseline inside
/// RadzenButton's <c>.rz-button-box</c> wrapper with no spacing.
/// </summary>
public sealed class WashiFormLayoutGuardTests
{
    private static readonly string AppCss = File.ReadAllText(Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "app.css"));

    [Fact]
    public void FlowForm_CapsFormWidth()
    {
        Assert.Contains(".flow-form", AppCss);
        Assert.Contains("max-width: 640px", AppCss);
    }

    [Fact]
    public void FlowField_LabelIsStyled()
    {
        Assert.Contains(".flow-field-label-text", AppCss);
    }

    [Fact]
    public void FlowButton_NativeVariantsAreStyled()
    {
        // FlowButton is a native <button> (#839): icon+label center directly on .flow-button
        // (inline-flex), no RadzenButton wrapper. The variant classes must be styled.
        Assert.Contains(".flow-button-primary", AppCss);
        Assert.Contains(".flow-button-secondary", AppCss);
        Assert.Contains(".flow-button-ghost", AppCss);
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
