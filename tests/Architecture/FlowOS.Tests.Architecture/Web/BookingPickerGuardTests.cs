namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guard for #857 (brief TRC-UI-FORMS-FIX-001 §5, GUID elimination): the New Booking page must pick
/// the client and slot through washi pickers — never a raw GUID or a manual capacity text input. If
/// this regresses, admins are back to pasting <c>Client GUID</c> / <c>Slot GUID</c> strings.
/// </summary>
public sealed class BookingPickerGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly string CreateBookingPage = File.ReadAllText(Path.Combine(
        RepoRoot, "src", "Web", "FlowOS.Web", "Components", "Pages", "Admin", "Bookings", "CreateBookingPage.razor"));

    private static readonly string AppCss = File.ReadAllText(Path.Combine(
        RepoRoot, "src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "app.css"));

    [Fact]
    public void NewBooking_UsesClientAndSlotPickers()
    {
        Assert.Contains("<FlowClientPicker", CreateBookingPage);
        Assert.Contains("<FlowSlotPicker", CreateBookingPage);
    }

    [Fact]
    public void NewBooking_HasNoRawGuidOrCapacityInputs()
    {
        Assert.DoesNotContain("Client GUID", CreateBookingPage);
        Assert.DoesNotContain("Slot GUID", CreateBookingPage);
        Assert.DoesNotContain("Slot capacity", CreateBookingPage);
    }

    [Fact]
    public void SlotPicker_OwnsFormRhythm()
    {
        Assert.Contains(".flow-slot-picker", AppCss);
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
