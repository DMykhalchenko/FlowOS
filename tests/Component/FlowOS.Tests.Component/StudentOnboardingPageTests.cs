using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Components.Pages.Onboarding;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

public sealed class StudentOnboardingPageTests : FlowOSTestContext
{
    private static readonly Guid ActorGuid = Guid.NewGuid();

    public StudentOnboardingPageTests()
    {
        Services.AddSingleton<IStudentClient>(new FakeStudentClient());
        Services.AddSingleton<IDisciplineTaxonomyReader>(new FakeTaxonomyReader());
    }

    [Fact]
    public async Task SubmitButton_DisabledUntilAtLeastOneDisciplineSelected()
    {
        var authState = BuildAuthState();
        var cut = Render<StudentOnboardingPage>(p => p.AddCascadingValue(authState));

        await cut.WaitForStateAsync(() => cut.Find("button.ob-btn--primary") is not null);

        var btn = cut.Find("button.ob-btn--primary");
        Assert.True(btn.HasAttribute("disabled"));
    }

    [Fact]
    public async Task SubmitButton_EnabledAfterSelectingDiscipline()
    {
        var authState = BuildAuthState();
        var cut = Render<StudentOnboardingPage>(p => p.AddCascadingValue(authState));

        await cut.WaitForStateAsync(() => cut.FindAll("input[type=checkbox]").Count > 0);

        var checkbox = cut.Find("input[type=checkbox]");
        checkbox.Change(true);

        var btn = cut.Find("button.ob-btn--primary");
        Assert.False(btn.HasAttribute("disabled"));
    }

    [Fact]
    public async Task SkipButton_IsAlwaysEnabled_BeforeSubmit()
    {
        var authState = BuildAuthState();
        var cut = Render<StudentOnboardingPage>(p => p.AddCascadingValue(authState));

        await cut.WaitForStateAsync(() => cut.Find("button.ob-btn--ghost") is not null);

        var skipBtn = cut.Find("button.ob-btn--ghost");
        Assert.False(skipBtn.HasAttribute("disabled"));
    }

    [Fact]
    public async Task RendersAllTaxonomyEntries_AsCheckboxes()
    {
        var authState = BuildAuthState();
        var cut = Render<StudentOnboardingPage>(p => p.AddCascadingValue(authState));

        await cut.WaitForStateAsync(() => cut.FindAll("input[type=checkbox]").Count > 0);

        var checkboxes = cut.FindAll("input[type=checkbox]");
        Assert.Equal(3, checkboxes.Count);
    }

    private static Task<AuthenticationState> BuildAuthState()
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.Name, "Alice"),
            new Claim("platform_actor_id", ActorGuid.ToString())
        };
        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        return Task.FromResult(new AuthenticationState(user));
    }

    private sealed class FakeStudentClient : IStudentClient
    {
        public Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult<StudentProfileDto?>(new StudentProfileDto(
                Guid.NewGuid(), actorId.Value, "Alice", "Active", [], false));

        public Task<StudentProfileDto> SetDisciplinePreferencesAsync(
            PlatformActorId actorId, IReadOnlyList<string> disciplines, CancellationToken ct)
            => Task.FromResult(new StudentProfileDto(
                Guid.NewGuid(), actorId.Value, "Alice", "Active", disciplines, false));

        public Task<StudentProfileDto> SkipOnboardingAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult(new StudentProfileDto(
                Guid.NewGuid(), actorId.Value, "Alice", "Active", [], true));

        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(
            PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<StudentFeedItemDto>>([]);
    }

    private sealed class FakeTaxonomyReader : IDisciplineTaxonomyReader
    {
        private static readonly IReadOnlyList<DisciplineTaxonomyEntry> Entries =
        [
            new DisciplineTaxonomyEntry("Hatha Yoga", "Earth"),
            new DisciplineTaxonomyEntry("Vinyasa", "Wood"),
            new DisciplineTaxonomyEntry("Yin", "Metal")
        ];

        public bool TryGetElement(string disciplineName, out string element)
        {
            var entry = Entries.FirstOrDefault(e =>
                string.Equals(e.Name, disciplineName, StringComparison.OrdinalIgnoreCase));
            element = entry?.Element ?? string.Empty;
            return entry is not null;
        }

        public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() => Entries;
    }
}
