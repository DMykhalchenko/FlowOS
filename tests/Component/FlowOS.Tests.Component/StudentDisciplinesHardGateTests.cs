using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Settings;
using FlowOS.Web.Security;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// #2945 — the student disciplines gate never raised ShellGateState, so HardGateActive stayed false on the
// very first screen a new account sees, and the dock's «Закрити» key rendered ENABLED. Pressing it went to
// /me/feed, which StudentMeLayout bounced straight back here: the door was offered and it silently returned
// the person to where they stood. Canon is explicit (DisciplineGate spec, §gate/§4a: hard-gate → Close
// disabled), and PractitionerGateLayout has always raised it; only this path was missed.
//
// This asserts the STATE the dock reads, not the markup that reads it: a text guard would have passed
// throughout the defect, since the page's markup was never wrong.
//
// #6951 — the gate is detected by the unified /settings page now (it used to be the standalone
// /me/settings/disciplines gate page): «Учень → Дисципліни» raises it for a blank student.
public sealed class StudentDisciplinesHardGateTests : FlowOSTestContext
{
    [Fact]
    public void StudentWithNoDisciplines_RaisesHardGate_SoCloseIsDisabled()
    {
        var gate = RenderGateFor([]);

        Assert.True(gate.HardGateActive);
        Assert.Equal("disciplines", gate.HardGateCategory);
    }

    [Fact]
    public void StudentWhoAlreadyChose_LeavesTheGateDown_SoCloseStaysReachable()
    {
        var gate = RenderGateFor(["Hatha"]);

        Assert.False(gate.HardGateActive);
    }

    [Fact]
    public void LeavingThePage_ReleasesTheGate_SoTheShellIsNeverStrandedLocked()
    {
        var gate = ShellGateFor([]);
        var rendered = RenderPage();
        rendered.WaitForAssertion(() => Assert.True(gate.HardGateActive));

        rendered.Instance.Dispose();

        Assert.False(gate.HardGateActive);
    }

    private ShellGateState RenderGateFor(IReadOnlyList<string> disciplines)
    {
        var gate = ShellGateFor(disciplines);
        var rendered = RenderPage();
        // The gate is resolved before any category mounts, so a mounted category is the signal it has settled.
        rendered.WaitForAssertion(() => Assert.NotEmpty(rendered.FindAll(".sgl")));
        return gate;
    }

    private ShellGateState ShellGateFor(IReadOnlyList<string> disciplines)
    {
        Services.AddSingleton<IStudentClient>(new StubStudentClient(disciplines));
        Services.AddSingleton<IDisciplineTaxonomyReader>(new StubTaxonomyReader());

        // StudentOnboardingState is internal to FlowOS.Web and the page injects it, so it is registered by
        // type rather than by name — widening its visibility for a test would be the wrong trade.
        var onboardingState = typeof(IStudentClient).Assembly
            .GetType("FlowOS.Web.Student.StudentOnboardingState")!;
        Services.AddScoped(onboardingState);

        // The shared test context allows every policy, which would make this student look like a Teacher/Host —
        // and a Teacher/Host is exempt from the student gate (#2687). Only a person who holds neither is the
        // one the gate exists for.
        Services.AddScoped<IClientPermissionCheck>(_ => new HoldsNothing());
        Services.GetRequiredService<ActiveFacetState>().SetFacet(AppFacet.Student);
        Navigation.NavigateTo("/settings?active=disciplines");

        return Services.GetRequiredService<ShellGateState>();
    }

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    private IRenderedComponent<SettingsPage> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
                .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
                .AddChildContent<SettingsPage>())
            .FindComponent<SettingsPage>();
    }

    private sealed class HoldsNothing : IClientPermissionCheck
    {
        public Task<bool> IsAuthorizedAsync(ClaimsPrincipal user, string policyName) => Task.FromResult(false);
    }

    private sealed class StubStudentClient(IReadOnlyList<string> disciplines) : IStudentClient
    {
        public Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<StudentProfileDto?>(new StudentProfileDto(
                Guid.NewGuid(), actorId.Value, "Test", "Active", disciplines, false, null, DateTimeOffset.UtcNow));

        public Task<StudentProfileDto> SetDisciplinePreferencesAsync(
            PlatformActorId actorId, string displayName, IReadOnlyList<string> selected, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<StudentProfileDto> SetLocationAsync(
            PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<StudentProfileDto> SetTeacherContactDisclosureAsync(PlatformActorId actorId, TeacherContactDisclosureKind kind, string? rawValue, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(
            PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudentFeedItemDto>>([]);
    }

    private sealed class StubTaxonomyReader : IDisciplineTaxonomyReader
    {
        public bool TryGetElement(string disciplineName, out string element)
        {
            element = "water";
            return true;
        }

        public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() =>
            [new("Hatha", "water"), new("Vinyasa", "fire")];
    }
}
