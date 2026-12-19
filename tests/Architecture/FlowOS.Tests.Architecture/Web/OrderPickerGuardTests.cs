namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guard for #864 (brief TRC-UI-FORMS-FIX-001 §5, GUID elimination): the Place Order page must pick the
/// client and products through washi pickers — never a raw "Client GUID" / "Product GUID" input. If this
/// regresses, admins are back to pasting GUID strings into an order.
/// </summary>
public sealed class OrderPickerGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly string PlaceOrderPage = File.ReadAllText(Path.Combine(
        RepoRoot, "src", "Web", "FlowOS.Web", "Components", "Pages", "Admin", "Shop", "PlaceOrderPage.razor"));

    private static readonly string AppCss = File.ReadAllText(Path.Combine(
        RepoRoot, "src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "app.css"));

    [Fact]
    public void PlaceOrder_UsesClientAndProductPickers()
    {
        Assert.Contains("<FlowClientPicker", PlaceOrderPage);
        Assert.Contains("<FlowProductPicker", PlaceOrderPage);
    }

    [Fact]
    public void PlaceOrder_HasNoRawGuidInputs()
    {
        Assert.DoesNotContain("Client GUID", PlaceOrderPage);
        Assert.DoesNotContain("Product GUID", PlaceOrderPage);
    }

    [Fact]
    public void ProductPicker_OwnsFormRhythm()
    {
        Assert.Contains(".flow-product-picker", AppCss);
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
