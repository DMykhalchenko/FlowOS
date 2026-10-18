using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Settings;
using FlowOS.Web.Settings;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// #2231 — the Student settings surface (now the unified /settings tree, #6951) had the same literal `Error="_error"` binding bug the
// Practitioner page already carried a guard for (#1890). A literal binding always renders the text
// "_error" as a role=alert instead of the field's value. This guard mirrors that regression test.
public sealed class SettingsPageStudentFacetTests : FlowOSTestContext
{
    [Fact]
    public void DisciplinesChips_BindsErrorAsExpression_NotLiteralString()
    {
        // #5611 — conditional on the hard gate now (outside it, a rejection surfaces via the row's own
        // flow-inline-message instead of DisciplineMultiSelect's Error prop) — see PractitionerSettingsPageTests'
        // twin of this guard for the same shape.
        // The picker moved into its own body when the three per-facet pages became one tree (#6951).
        var markup = File.ReadAllText(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Shared", "Settings", "StudentDisciplinesSettingsBody.razor"));

        Assert.DoesNotContain("Error=\"_error\"", markup);
        Assert.Contains("Error=\"@(GateActive ? _error : null)\"", markup);
    }

    // #2571 — «Оплата» IS NOT GATED ON ALREADY HAVING A CARD, and must never be again.
    //
    // This test used to assert the OPPOSITE. #2272 gated both the ring entry and the render branch on
    // `_hasStoredPaymentMethods`, and a code review then added a guard test to make sure the gate was
    // applied in BOTH places — so the suite pinned the gate in place and called it correctness.
    //
    // But a card is saved by PAYING FOR A CLASS, and the only screen that shows your cards lived behind
    // that very tab. So the tab was a room whose door is inside the room: visible only to someone who
    // already had a card, and there was nowhere else to get one. No live user could ever open it, and
    // the guard test made sure it stayed that way. A gate that is airtight is not the same as a gate
    // that should exist.
    //
    // The condition it guarded is gone; this asserts it stays gone, at the source, because that is where
    // the defect can come back.
    [Fact]
    public void PaymentsCategory_IsNotGatedOnAlreadyHavingACard()
    {
        var markup = File.ReadAllText(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Settings", "SettingsPage.razor"));

        Assert.DoesNotContain("_hasStoredPaymentMethods", markup);
        Assert.Contains("case SettingsTree.PaymentMethods:", markup);

        // And the tree itself lists it for a student unconditionally — no visibility rule can hide it.
        var node = SettingsTree.Find(SettingsTree.PaymentMethods)!;
        Assert.True(SettingsTree.IsVisible(node, new SettingsTreeContext(AppFacet.Student)));
    }

    // #3379 — /me/settings?active=disciplines opened with a stale tab active instead of Дисципліни.
    // Root cause: `_active` was resolved from the `?active=` query inside OnInitialized, which Blazor
    // calls exactly ONCE per component instance. The router reuses this same instance across a
    // query-string-only navigation (e.g. the user clicks a different tab, then follows a link to a new
    // ?active= value) — OnInitialized never re-runs, so the previously-clicked tab stayed active
    // regardless of the query the page was just navigated to. OnParametersSet runs on EVERY navigation,
    // including the first, so the query-driven resolution must live there instead.
    //
    // A full render-based reproduction would need bUnit to re-supply [SupplyParameterFromQuery] on an
    // already-mounted component instance the way a real `<Router>` does — bUnit 2.7.2 exposes no API for
    // that without wiring up a full Router test harness. This guard pins the fix at the source, where the
    // defect lives: the query-resolution line must be inside OnParametersSet, not (only) OnInitialized.
    // The bug was confirmed live via raw-CDP against a running dev server before this fix (issue #3379).
    [Fact]
    public void ActiveTab_IsResolvedFromQueryInOnParametersSet_SoASameInstanceNavigationIsNotStuckOnAStaleTab()
    {
        var markup = File.ReadAllText(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Settings", "SettingsPage.razor"));

        var onParametersSetIdx = markup.IndexOf("protected override void OnParametersSet()", StringComparison.Ordinal);
        Assert.True(onParametersSetIdx >= 0,
            "OnParametersSet must exist — it runs on every navigation (including the first), unlike " +
            "OnInitialized which runs only once per component instance.");

        var onInitializedIdx = markup.IndexOf("protected override void OnInitialized()", StringComparison.Ordinal);
        Assert.True(onInitializedIdx >= 0 && onInitializedIdx < onParametersSetIdx);

        var onInitializedBody = markup[onInitializedIdx..onParametersSetIdx];
        Assert.DoesNotContain("RequestedActive", onInitializedBody);

        // OnParametersSet re-derives the active category (`Apply`) on every navigation, and `Apply` is what
        // reads the query — so a query-only navigation can never leave the previous tab active.
        var onParametersSetBody = markup[onParametersSetIdx..markup.IndexOf("private int _resolveGeneration", StringComparison.Ordinal)];
        Assert.Contains("Apply();", onParametersSetBody);
        var applyBody = markup[markup.IndexOf("private void Apply()", StringComparison.Ordinal)..];
        Assert.Contains("RequestedActive", applyBody[..applyBody.IndexOf("private void RefreshCategories()", StringComparison.Ordinal)]);
    }

    // #5611 — outside the hard gate, the disciplines category autosaves like every other settings
    // row: no page-level save button, and a toggle commits directly (SetDisciplinePreferencesAsync
    // only — no gate completion, no navigation) with a quiet success confirmation. Mirrors
    // PractitionerSettingsPageTests' twin of this test.
    [Fact]
    public void DeepLink_ActiveDisciplines_OutsideHardGate_TogglingSavesInline_WithNoSaveRow()
    {
        var studentClient = new SpyStudentClient();
        Services.AddSingleton<IStudentClient>(studentClient);
        Services.AddSingleton<IDisciplineTaxonomyReader>(new OneEntryTaxonomyReader());
        Services.AddSingleton<StudentOnboardingState>();
        Services.AddSingleton<ShellGateState>();

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        // The unified page decides its sections by the ACTIVE facet (a student, here).
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Student);

        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/settings?active=disciplines");

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<SettingsPage>());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".dms-tag")));
        // #7150 — the personal-role settings pages render the tag cloud, not the checkbox list.
        Assert.Empty(cut.FindAll(".dms-row"));
        Assert.Empty(cut.FindAll(".settings-save-row"));

        cut.Find(".dms-tag").Click();

        cut.WaitForAssertion(() => Assert.True(studentClient.SetDisciplinePreferencesCalled));
        Assert.Contains("flow-inline-message-success", cut.Markup);
        // Still on the disciplines category — an inline save never navigates away.
        Assert.Contains("active=disciplines", nav.Uri);
    }

    // #8025 — Identity.Name is the UserName, which is the e-mail for a phone-registered account. It must never
    // reach the defensive provisioning as the profile's name; a real name still passes through. The fallback is
    // Shared["Facet.Student"], which resolves to the EN copy "Student" under the test culture (no uk resources loaded).
    [Theory]
    [InlineData("stand.student@demo.flowos.ua", "Student")]
    [InlineData("  ", "Student")]
    [InlineData("Olena Koval", "Olena Koval")]
    public void DisciplinesSave_NeverNamesTheProfileByTheAccountEmail(string accountName, string expectedName)
    {
        var studentClient = new SpyStudentClient();
        Services.AddSingleton<IStudentClient>(studentClient);
        Services.AddSingleton<IDisciplineTaxonomyReader>(new OneEntryTaxonomyReader());
        Services.AddSingleton<StudentOnboardingState>();
        Services.AddSingleton<ShellGateState>();

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Name, accountName),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Student);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/settings?active=disciplines");

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<SettingsPage>());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".dms-tag")));
        cut.Find(".dms-tag").Click();

        cut.WaitForAssertion(() => Assert.True(studentClient.SetDisciplinePreferencesCalled));
        Assert.Equal(expectedName, studentClient.LastDisplayName);
    }

    // #7118 — the student's disciplines tab is the bare word (the owner shortened #5601's «які вивчаю»); the teacher's
    // keeps its own wording. The student's «Люди» tab names who is in it, and only there; the teacher's is «Контакти» (#7124), the space tab stays «Люди».
    [Fact]
    public void StudentTabs_AreDisciplinesAndTeachers_OtherLensesKeepTheirWording()
    {
        Assert.Equal("Disciplines.SectionDisciplines", SettingsTree.Find(SettingsTree.Disciplines)!.LabelKey);
        Assert.Equal("Settings.Section.Teachers", SettingsTree.Find(SettingsTree.StudentPeople)!.LabelKey);
        Assert.Equal("Disciplines.SectionDisciplines.Teach", SettingsTree.Find(SettingsTree.TeachDisciplines)!.LabelKey);
        // #7124 — the teacher's «Люди» tab became «Контакти»; only the space tab keeps «Люди».
        Assert.Equal("Settings.Section.Contacts", SettingsTree.Find(SettingsTree.TeacherPeople)!.LabelKey);
        Assert.Equal("Settings.Section.People", SettingsTree.Find(SettingsTree.SpacePeople)!.LabelKey);
    }

    // #5611 — one real entry so the outside-gate autosave test has a row to toggle.
    private sealed class OneEntryTaxonomyReader : IDisciplineTaxonomyReader
    {
        public bool TryGetElement(string disciplineName, out string element)
        {
            element = "wood";
            return true;
        }

        public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() => [new("Yoga", "wood")];
    }

    // #5611 — records whether SetDisciplinePreferencesAsync was called, so the outside-hard-gate
    // autosave test can assert a save actually happened.
    private sealed class SpyStudentClient : IStudentClient
    {
        public bool SetDisciplinePreferencesCalled { get; private set; }

        public string? LastDisplayName { get; private set; }

        public Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<StudentProfileDto?>(new StudentProfileDto(
                Guid.NewGuid(), actorId.Value, "Student", "Active", ["Yoga"], false, null, DateTimeOffset.UtcNow));

        public Task<StudentProfileDto> SetDisciplinePreferencesAsync(PlatformActorId actorId, string displayName, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
        {
            SetDisciplinePreferencesCalled = true;
            LastDisplayName = displayName;
            return Task.FromResult(new StudentProfileDto(
                Guid.NewGuid(), actorId.Value, displayName, "Active", disciplines, false, null, DateTimeOffset.UtcNow));
        }

        public Task<StudentProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<StudentProfileDto> SetTeacherContactDisclosureAsync(PlatformActorId actorId, TeacherContactDisclosureKind kind, string? rawValue, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => throw new NotSupportedException();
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
