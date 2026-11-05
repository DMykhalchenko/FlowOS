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

// #6959 (owner, 04.11) — a student has no first-run disciplines gate. This used to assert the opposite (#2945: the gate must raise
// ShellGateState so the dock's «Закрити» is disabled); the gate is gone for a student, so the assertion that matters now is that a
// blank student is NOT held: the shell stays unlocked and no category is withheld. Teacher and space keep their gate (a required
// field of activating the role) — those are covered by their own tests.
public sealed class StudentDisciplinesHardGateTests : FlowOSTestContext
{
    [Fact]
    public void StudentWithNoDisciplines_IsNotHeld_TheShellStaysUnlocked()
    {
        var gate = RenderGateFor([]);

        Assert.False(gate.HardGateActive);
        Assert.Null(gate.HardGateCategory);
    }

    [Fact]
    public void StudentWhoAlreadyChose_IsNotHeldEither()
    {
        var gate = RenderGateFor(["Hatha"]);

        Assert.False(gate.HardGateActive);
    }

    [Fact]
    public void StudentWithNoDisciplines_StillSeesTheOptionalDisciplinesRow()
    {
        ShellGateFor([]);
        var rendered = RenderPage();

        rendered.WaitForAssertion(() => Assert.NotEmpty(rendered.FindAll(".sgl")));
        Assert.Empty(rendered.FindAll(".settings-save-row"));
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

        // The shared test context allows every policy, which would make this student look like a Teacher/Host —
        // and a Teacher/Host is exempt from the student gate (#2687). Only a person who holds neither is the
        // one the gate exists for.
        Services.AddScoped<IClientPermissionCheck>(_ => new HoldsNothing());
        ViewAs(AppFacet.Student);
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
