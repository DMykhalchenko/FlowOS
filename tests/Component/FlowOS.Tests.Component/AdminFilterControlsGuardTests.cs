namespace FlowOS.Tests.Component;

// Guard for #937: the admin list filter dropdowns must use the washi FlowSelect component, not a raw
// native <select> (which renders an unstyled box on desktop and a wheel picker on iOS, breaking the
// washi contract). FlowSelect and a raw <select class="flow-select"> render identical markup, so this
// asserts the .razor source uses the component rather than the native element.
public sealed class AdminFilterControlsGuardTests
{
    // ── FilterDropdown_UsesFlowSelect_NotRawNativeSelect: RETIRED (#2514) ──────────────────────────
    // This guard protected the status-filter dropdowns on the admin lists. Its rule was stated here from
    // the start: "it protects admin lists, and admin lists are being retired. When the last entry goes, so
    // does the guard." /admin/notifications was the last entry — its list folded into the «Сповіщення»
    // feed cell (status became the AXIS, which is what a status filter was really for), and no surface it
    // guarded still exists. A Theory with no data is not a guard, it is a compile error pretending to be
    // one — so the guard goes, exactly as it said it would.

    // Guard for #935 (F6): admin list pages must filter clients via FlowClientPicker (name/email search),
    // never a raw client-GUID input — studio admins are non-technical and must not see or type UUIDs.
    // ── ClientFilter_UsesFlowClientPicker_NotRawGuidInput: RETIRED (#2536) ────────────────────────
    // It guarded the client-picker on the admin lists that were gated behind picking a client. Every one of
    // them has folded into a feed cell, where the «Load» smell itself is gone: the cell shows the studio's
    // rows without asking who to look at first. /admin/bookings was the last entry, and a Theory with no
    // data is a compile error pretending to be a guard.

    // Guard for #939: the notification-preferences matrix must use the washi FlowCheckbox, not a raw
    // <input type="checkbox"> (inconsistent, unstyled control).
    // ── NotificationPreferences_UseFlowCheckbox_NotRawInput: RETIRED (#2799) ──────────────────────
    // It guarded /admin/notifications/preferences — the admin-edits-a-client's-preferences matrix. The
    // /admin/* fold orphaned that page (reachable only by typing the URL), and self-service preferences
    // (#2143) already let each person manage their own opt-outs from the settings surface, so the admin
    // matrix was redundant. The page was deleted; a guard over a deleted file asserts nothing.

    // ── Attendance_LookupUsesClientPicker_NotRawBookingGuid: RETIRED (#2527) ──────────────────────
    // It guarded /admin/attendance's client-picker lookup. That surface is gone — and NOT folded into a
    // cell: it wrote the SUPERSEDED AttendanceRecord model, while attendance is marked on the class roster
    // (ActOccurrence, ADR-0012's "constitutional successor"). There is no lookup left to protect, and a
    // guard over a deleted page asserts nothing.

    // Guard for #983: studio settings OAuth toggles must be interactive (FlowButton), not a native
    // server-side <form method="post"> to the (now removed) /account/*-sign-in-enabled endpoints.
    [Fact]
    public void StudioSettings_OAuthToggles_AreInteractive_NotFormPost()
    {
        var content = File.ReadAllText(Path.Combine(FindRepoRoot(),
            "src/Web/FlowOS.Web.UI/Components/Pages/Admin/Settings/StudioSettingsPage.razor"));

        Assert.DoesNotContain("sign-in-enabled", content);
        Assert.DoesNotContain("method=\"post\"", content);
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
