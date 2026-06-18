using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Components.Pages;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

public sealed class DiscoverPageTests : FlowOSTestContext
{
    private static readonly Guid ActorGuid = Guid.NewGuid();

    public DiscoverPageTests()
    {
        Services.AddSingleton<IDisciplineTaxonomyReader>(new FakeTaxonomyReader());
        Services.AddSingleton<IStudentClient>(new FakeStudentClient([]));
        Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient([]));
    }

    [Fact]
    public async Task DiscoverPage_NoPreferences_ShowsAllSwatches()
    {
        var authState = BuildAuthState();
        var cut = Render<DiscoverPage>(p => p.AddCascadingValue(authState));

        await cut.WaitForStateAsync(() => cut.FindAll("button.disc-swatch").Count == 5);

        Assert.Equal(5, cut.FindAll("button.disc-swatch").Count);
    }

    [Fact]
    public async Task DiscoverPage_ElementSwatch_ToggleSelection()
    {
        var authState = BuildAuthState();
        var cut = Render<DiscoverPage>(p => p.AddCascadingValue(authState));

        await cut.WaitForStateAsync(() => cut.FindAll("button.disc-swatch").Count == 5);

        var swatch = cut.Find("button.disc-swatch--wood");
        Assert.False(swatch.ClassList.Contains("disc-swatch--active"));

        swatch.Click();

        cut.WaitForState(() => cut.Find("button.disc-swatch--wood").ClassList.Contains("disc-swatch--active"));
        Assert.True(cut.Find("button.disc-swatch--wood").ClassList.Contains("disc-swatch--active"));
    }

    [Fact]
    public async Task DiscoverPage_WithStudentPreferences_PreSelectsMatchingElements()
    {
        Services.AddSingleton<IStudentClient>(
            new FakeStudentClient(["Vinyasa"])); // Vinyasa → Wood
        var authState = BuildAuthState();
        var cut = Render<DiscoverPage>(p => p.AddCascadingValue(authState));

        await cut.WaitForStateAsync(() => !cut.FindAll("button.disc-swatch").Any(b => b.HasAttribute("aria-busy")));

        var woodSwatch = cut.Find("button.disc-swatch--wood");
        Assert.True(woodSwatch.ClassList.Contains("disc-swatch--active"));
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
        private readonly IReadOnlyList<string> _preferences;

        public FakeStudentClient(IReadOnlyList<string> preferences) => _preferences = preferences;

        public Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult<StudentProfileDto?>(new StudentProfileDto(
                Guid.NewGuid(), actorId.Value, "Alice", "Active", _preferences, false));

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

    private sealed class FakeDiscoverClient : IDiscoverClient
    {
        private readonly IReadOnlyList<PractitionerSearchResultReadModel> _results;

        public FakeDiscoverClient(IReadOnlyList<PractitionerSearchResultReadModel> results)
            => _results = results;

        public Task<IReadOnlyList<PractitionerSearchResultReadModel>> SearchPractitionersAsync(
            IReadOnlyList<string>? elements, IReadOnlyList<string>? disciplines,
            int pageSize, CancellationToken ct)
            => Task.FromResult(_results);

        public Task<IReadOnlyList<SpaceSearchResultDto>> SearchSpacesAsync(
            IReadOnlyList<string>? disciplineNames, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<SpaceSearchResultDto>>([]);
    }

    private sealed class FakeTaxonomyReader : IDisciplineTaxonomyReader
    {
        private static readonly IReadOnlyList<DisciplineTaxonomyEntry> Entries =
        [
            new DisciplineTaxonomyEntry("Hatha Yoga", "Earth"),
            new DisciplineTaxonomyEntry("Vinyasa", "Wood"),
            new DisciplineTaxonomyEntry("Yin Yoga", "Metal")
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
