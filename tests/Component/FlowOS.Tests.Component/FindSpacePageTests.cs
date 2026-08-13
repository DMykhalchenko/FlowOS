using System.Security.Claims;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #1895 — errors must never leak a raw exception message, and the two distinct empty-state
// causes (no disciplines configured vs. zero matches) must read differently (page-canon §8).
public sealed class FindSpacePageTests : FlowOSTestContext
{
    public FindSpacePageTests()
    {
        Services.AddSingleton<IDisciplineTaxonomyReader>(new NullTaxonomyReader());
    }

    [Fact]
    public void SearchFailure_ShowsFriendlyMessage_NotRawExceptionText()
    {
        var practitionerClient = new FakePractitionerClient
        {
            Profile = new PractitionerProfileDto(
                Guid.NewGuid(), Guid.NewGuid(), "Practitioner", "practitioner", "Active",
                [new DisciplineDto("Yoga", "Movement", "wood")], [], null, null, DateTimeOffset.UtcNow),
        };
        var discoverClient = new FakeDiscoverClient
        {
            Throws = new InvalidOperationException("space.search_unavailable"),
        };
        Services.AddSingleton<IPractitionerClient>(practitionerClient);
        Services.AddSingleton<IDiscoverClient>(discoverClient);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fsp-error")));
        Assert.DoesNotContain("space.search_unavailable", cut.Markup);
    }

    [Fact]
    public void NoDisciplinesConfigured_ShowsSetDisciplinesMessage()
    {
        var practitionerClient = new FakePractitionerClient
        {
            Profile = new PractitionerProfileDto(
                Guid.NewGuid(), Guid.NewGuid(), "Practitioner", "practitioner", "Active",
                [], [], null, null, DateTimeOffset.UtcNow),
        };
        Services.AddSingleton<IPractitionerClient>(practitionerClient);
        Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient());

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("Set your disciplines", cut.Markup));
        Assert.DoesNotContain("Try adjusting them", cut.Markup);
    }

    [Fact]
    public void DisciplinesConfigured_ZeroMatches_ShowsDistinctMessage()
    {
        var practitionerClient = new FakePractitionerClient
        {
            Profile = new PractitionerProfileDto(
                Guid.NewGuid(), Guid.NewGuid(), "Practitioner", "practitioner", "Active",
                [new DisciplineDto("Yoga", "Movement", "wood")], [], null, null, DateTimeOffset.UtcNow),
        };
        Services.AddSingleton<IPractitionerClient>(practitionerClient);
        Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient { Results = [] });

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("Try adjusting them", cut.Markup));
        Assert.DoesNotContain("Set your disciplines", cut.Markup);
    }

    // #3611 — .disc-tag rendered with no backing CSS anywhere in the shipped app, so every element
    // tag looked identical. A class-name-present assertion would have shipped this bug too — it must
    // be the resolved COLOUR that differs between elements.
    [Fact]
    public void DisciplineTags_ResolveToDistinctColoursPerElement()
    {
        var practitionerClient = new FakePractitionerClient
        {
            Profile = new PractitionerProfileDto(
                Guid.NewGuid(), Guid.NewGuid(), "Practitioner", "practitioner", "Active",
                [new DisciplineDto("Yoga", "Movement", "wood")], [], null, null, DateTimeOffset.UtcNow),
        };
        var discoverClient = new FakeDiscoverClient
        {
            Results =
            [
                new SpaceSearchResultDto(Guid.NewGuid(), "Studio", "studio", ["Yoga", "Boxing"]),
            ],
        };
        Services.AddSingleton<IPractitionerClient>(practitionerClient);
        Services.AddSingleton<IDiscoverClient>(discoverClient);
        Services.AddSingleton<IDisciplineTaxonomyReader>(new PerDisciplineTaxonomyReader());

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("disc-tag--wood", cut.Markup));
        Assert.Contains("disc-tag--fire", cut.Markup);

        var css = ReadFindSpacePageCss();
        var woodColour = ResolveDiscTagColour(css, "wood");
        var fireColour = ResolveDiscTagColour(css, "fire");

        Assert.NotNull(woodColour);
        Assert.NotNull(fireColour);
        Assert.NotEqual(woodColour, fireColour);
    }

    private static string ReadFindSpacePageCss()
    {
        var path = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages",
            "Practitioner", "FindSpacePage.razor.css");
        Assert.True(File.Exists(path), $"FindSpacePage.razor.css not found at {path}");
        return File.ReadAllText(path);
    }

    private static string? ResolveDiscTagColour(string css, string element)
    {
        var match = Regex.Match(css, $@"\.disc-tag--{element}\s*\{{[^}}]*color:\s*var\(--[a-z0-9-]+-ink,\s*(#[0-9a-fA-F]{{3,8}})\)");
        return match.Success ? match.Groups[1].Value : null;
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

    private sealed class PerDisciplineTaxonomyReader : IDisciplineTaxonomyReader
    {
        public bool TryGetElement(string disciplineName, out string element)
        {
            element = disciplineName switch
            {
                "Boxing" => "fire",
                _ => "wood",
            };
            return true;
        }

        public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() => [];
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<FindSpacePage>());
    }

    private sealed class NullTaxonomyReader : IDisciplineTaxonomyReader
    {
        public bool TryGetElement(string disciplineName, out string element)
        {
            element = "wood";
            return true;
        }

        public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() => [];
    }

    private sealed class FakePractitionerClient : IPractitionerClient
    {
        public PractitionerProfileDto? Profile { get; set; }

        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(Profile);

        public Task<PractitionerProfileDto> CreateProfileAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> ActivateProfileAsync(PractitionerProfileId profileId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> SetDisciplinesAsync(PractitionerProfileId profileId, IReadOnlyList<(string Name, string Category)> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> AddDisciplineAsync(PractitionerProfileId profileId, string name, string category, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> RemoveDisciplineAsync(PractitionerProfileId profileId, string name, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public IReadOnlyList<DisciplineTaxonomyEntry> GetDisciplineTaxonomy() => [];

        public Task<PublicPractitionerProfileDto?> GetPublicProfileBySlugAsync(string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetPracticeSinceAsync(PlatformActorId actorId, int? year, CancellationToken ct) => throw new NotSupportedException();



        public Task<PractitionerProfileDto> SetBioAsync(PlatformActorId id, string? bio, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> SetDefaultGalleryItemAsync(PlatformActorId actorId, string? itemRef, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PracticeQualitiesDto?> GetPracticeQualitiesAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class FakeDiscoverClient : IDiscoverClient
    {
        public IReadOnlyList<SpaceSearchResultDto> Results { get; set; } = [];
        public Exception? Throws { get; set; }

        public Task<IReadOnlyList<PractitionerSearchResultReadModel>> SearchPractitionersAsync(
            IReadOnlyList<string>? elements, IReadOnlyList<string>? disciplines, string? locality, int pageSize, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<SpaceSearchResultDto>> SearchSpacesAsync(
            IReadOnlyList<string>? disciplineNames, CancellationToken ct)
            => Throws is not null ? throw Throws : Task.FromResult(Results);
    }
}
