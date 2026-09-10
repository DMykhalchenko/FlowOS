using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #3886 — ProfileBioEditBody's location row now offers the same suggestion-driven entry as
// StudioSettingsBody's city row, via the shared PlaceSuggestField. Unlike StudioSettingsBody this body
// batches into the contextual dock's Save (#2823) — a selected suggestion updates the local field only,
// nothing is persisted until Save is pressed.
public sealed class ProfileBioEditBodyTests : FlowOSTestContext
{
    private readonly FakePractitionerClient _client = new();
    private readonly Guid _actorId = Guid.NewGuid();

    public ProfileBioEditBodyTests()
    {
        Services.AddSingleton<IPractitionerClient>(_client);
    }

    [Fact]
    public void SelectingALocationSuggestion_UpdatesTheFieldButDoesNotSaveYet()
    {
        _client.Profile = MakeProfile(location: null);
        // The "resolve" mock must be configured BEFORE the component's first render — its own
        // OnAfterRenderAsync imports the module immediately (photon is the always-on default), and a
        // setup registered afterward never reaches the reference that import already returned.
        var body = Render(new PlaceSuggestField.ResolvedPlace("Some Street", "Одеса", 1, 2));
        var locationField = body.FindComponent<PlaceSuggestField>();

        locationField.WaitForAssertion(() => Assert.NotEmpty(locationField.FindAll("input[name=practitioner-city]")));

        locationField.InvokeAsync(() => locationField.Instance.OnSuggestions([
            new PlaceSuggestField.PlaceSuggestion("place-1", "Some Street", "Одеса, Україна")
        ]));

        locationField.WaitForAssertion(() => Assert.NotEmpty(locationField.FindAll(".psf-opt")));
        locationField.Find(".psf-opt").Click();

        locationField.WaitForAssertion(() =>
            Assert.Equal("Одеса", locationField.Find("input[name=practitioner-city]").GetAttribute("value")));

        // The dock's Save has not been pressed — nothing persisted yet.
        Assert.False(_client.SetLocationCalled);
    }

    [Fact]
    public void TypedLocation_PersistsOnlyWhenSavePressed()
    {
        _client.Profile = MakeProfile(location: null);
        var body = Render();

        body.Find("input[name=practitioner-city]").Change("Львів");
        Assert.False(_client.SetLocationCalled);

        // Trigger the dock's save through the client-facing path this body registers on init.
        body.InvokeAsync(() => _saveInvoker!());

        Assert.True(_client.SetLocationCalled);
        Assert.Equal("Львів", _client.LastLocation);
    }

    // #5129 — the handle field. The four behaviours the canon spec commits to: the field carries the
    // loaded slug, an UNCHANGED handle writes nothing, a changed one writes exactly once with the
    // normalized value, and a taken one is said so before Save is ever pressed.
    [Fact]
    public void HandleField_RendersTheLoadedSlug()
    {
        _client.Profile = MakeProfile(location: null, slug: "hanna-yoga");
        var body = Render();

        Assert.Equal("hanna-yoga", body.Find("input[name=practitioner-slug]").GetAttribute("value"));
    }

    [Fact]
    public async Task UnchangedHandle_IsNotWrittenOnSave()
    {
        _client.Profile = MakeProfile(location: null, slug: "hanna-yoga");
        var body = Render();

        body.Find("textarea[name=practitioner-bio]").Change("Про мене");
        // Awaited: a negative assertion after a fire-and-forget save passes vacuously when the save has
        // simply not run yet.
        await body.InvokeAsync(() => _saveInvoker!());

        // The uniqueness guard would reject the profile's own slug as a collision with itself if this
        // fired — and re-saving an unrelated field must not be able to fail on the handle.
        Assert.False(_client.SetSlugCalled);
    }

    [Fact]
    public async Task ChangedHandle_IsNormalizedAndWrittenOnSave()
    {
        _client.Profile = MakeProfile(location: null, slug: "hanna-yoga");
        var body = Render();

        body.Find("input[name=practitioner-slug]").Change("  Hanna-Yoga-Kyiv  ");
        await body.InvokeAsync(() => _saveInvoker!());

        Assert.True(_client.SetSlugCalled);
        Assert.Equal("hanna-yoga-kyiv", _client.LastSlug);
    }

    [Fact]
    public void ChangedHandle_WarnsThatTheOldAddressBreaks_BeforeSave()
    {
        _client.Profile = MakeProfile(location: null, slug: "hanna-yoga");
        var body = Render();

        Assert.Empty(body.FindAll(".pbe-slug-warning"));

        body.Find("input[name=practitioner-slug]").Change("hanna-yoga-kyiv");

        body.WaitForAssertion(() => Assert.NotEmpty(body.FindAll(".pbe-slug-warning")));
        // The warning names the OLD url — the one about to stop resolving, not the new one.
        Assert.Contains("hanna-yoga", body.Find(".pbe-slug-warning").TextContent);
        Assert.False(_client.SetSlugCalled);
    }

    [Fact]
    public void TakenHandle_IsReportedOnCommit_WithoutWriting()
    {
        _client.Profile = MakeProfile(location: null, slug: "hanna-yoga");
        _client.SlugAvailable = false;
        var body = Render();

        body.Find("input[name=practitioner-slug]").Change("taken-handle");

        body.WaitForAssertion(() => Assert.NotEmpty(body.FindAll(".pbe-slug-taken")));
        Assert.Equal("taken-handle", _client.LastCheckedSlug);
        Assert.Empty(body.FindAll(".pbe-slug-invalid"));
        Assert.Empty(body.FindAll(".pbe-slug-free"));
        Assert.False(_client.SetSlugCalled);
    }

    [Fact]
    public void FreeHandle_IsReportedOnCommit()
    {
        _client.Profile = MakeProfile(location: null, slug: "hanna-yoga");
        var body = Render();

        body.Find("input[name=practitioner-slug]").Change("hanna-yoga-kyiv");

        body.WaitForAssertion(() => Assert.NotEmpty(body.FindAll(".pbe-slug-free")));
        Assert.Empty(body.FindAll(".pbe-slug-taken"));
    }

    [Fact]
    public async Task RejectedHandle_SurfacesTheDomainMessageAndLeavesTheHandleWhereItWas()
    {
        _client.Profile = MakeProfile(location: null, slug: "hanna-yoga");
        _client.SetSlugThrows = new InvalidOperationException("practitioner.slug_already_taken");
        var body = Render();

        body.Find("input[name=practitioner-slug]").Change("taken-handle");
        await body.InvokeAsync(() => _saveInvoker!());

        body.WaitForAssertion(() => Assert.NotEmpty(body.FindAll(".flow-inline-message-error")));
        // The handle is written LAST, so the benign fields did persist — what must NOT have happened is
        // the handle moving. The warning still standing is the visible half of the same fact.
        Assert.True(_client.SetBioCalled);
        Assert.Null(_client.LastSlug);
        Assert.NotEmpty(body.FindAll(".pbe-slug-warning"));
    }

    [Fact]
    public async Task ClearedHandle_IsRefusedBeforeAnythingIsWritten()
    {
        _client.Profile = MakeProfile(location: null, slug: "hanna-yoga");
        var body = Render();

        body.Find("input[name=practitioner-slug]").Change("");
        // Said on commit, not only at Save — practitioner.slug_required is otherwise unreachable.
        body.WaitForAssertion(() => Assert.NotEmpty(body.FindAll(".pbe-slug-invalid")));
        // An empty handle is not SOMEONE ELSE'S handle. Asserting the absence is what makes the
        // presence above mean the state it names.
        Assert.Empty(body.FindAll(".pbe-slug-taken"));

        await body.InvokeAsync(() => _saveInvoker!());

        Assert.NotEmpty(body.FindAll(".flow-inline-message-error"));
        Assert.False(_client.SetBioCalled);
        Assert.False(_client.SetSlugCalled);
    }

    [Fact]
    public async Task MalformedHandle_IsReportedAsAShapeError_NotAsTaken()
    {
        _client.Profile = MakeProfile(location: null, slug: "hanna-yoga");
        // What the real repository does: PractitionerSlug.From runs inside the query predicate.
        _client.AvailabilityThrows = new InvalidOperationException("practitioner.slug_format_invalid");
        var body = Render();

        body.Find("input[name=practitioner-slug]").Change("not a slug");

        body.WaitForAssertion(() => Assert.NotEmpty(body.FindAll(".pbe-slug-invalid")));
        // The whole point of this test's NAME, and until #5129's review it was unassertable: both
        // states rendered the same class, so this could not have failed had the shape error been
        // reported as taken.
        Assert.Empty(body.FindAll(".pbe-slug-taken"));
        Assert.Empty(body.FindAll(".pbe-slug-free"));
        await Task.CompletedTask;
    }

    [Fact]
    public void HandleHint_ShowsTheNormalizedUrl_NotWhatWasTyped()
    {
        _client.Profile = MakeProfile(location: null, slug: "hanna-yoga");
        var body = Render();

        body.Find("input[name=practitioner-slug]").Change("HANNA-Kyiv");

        // The write lowercases, so a hint echoing the typed casing would promise an address nobody can
        // reach. Positive half of the assertion first: the hint line exists and names the host.
        var hint = body.FindAll(".lf-hint").Select(e => e.TextContent).First(t => t.Contains("/p/"));
        Assert.Contains("/p/hanna-kyiv", hint);
        Assert.DoesNotContain("HANNA", hint);
    }

    private Func<Task>? _saveInvoker;

    private IRenderedComponent<ProfileBioEditBody> Render(PlaceSuggestField.ResolvedPlace? resolved = null)
    {
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Geo:SuggestionProvider"] = "photon" })
            .Build());
        JSInterop.Mode = JSRuntimeMode.Loose;
        var module = JSInterop.SetupModule("./js/geo-suggest.js");
        // resolve() lives on the per-instance HANDLE start() returns (#3886). No explicit "start" setup
        // needed: bUnit's Loose mode auto-answers an unconfigured InvokeAsync<IJSObjectReference> with a
        // working loose-mode reference (not null), and its own invocations route through this module's
        // registered Setups below.
        module.Setup<PlaceSuggestField.ResolvedPlace?>("resolve", _ => true).SetResult(resolved);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, _actorId.ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var wrapper = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<ProfileBioEditBody>());

        var body = wrapper.FindComponent<ProfileBioEditBody>();
        var dock = Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>();
        _saveInvoker = () => dock.Current?.OnSave.InvokeAsync() ?? Task.CompletedTask;
        return body;
    }

    private static PractitionerProfileDto MakeProfile(string? location, string slug = "practitioner-slug") => new(
        Guid.NewGuid(), Guid.NewGuid(), "Practitioner", slug, "Active",
        [], [], location, null, DateTimeOffset.UtcNow);

    private sealed class FakePractitionerClient : IPractitionerClient
    {
        public PractitionerProfileDto? Profile { get; set; }
        public bool SetLocationCalled { get; private set; }
        public string? LastLocation { get; private set; }
        // #5129
        public bool SlugAvailable { get; set; } = true;
        public bool SetSlugCalled { get; private set; }
        public string? LastSlug { get; private set; }
        public string? LastCheckedSlug { get; private set; }
        public Exception? SetSlugThrows { get; set; }
        public Exception? AvailabilityThrows { get; set; }

        public Task SetSlugAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
        {
            if (SetSlugThrows is not null)
                throw SetSlugThrows;
            SetSlugCalled = true;
            LastSlug = slug;
            return Task.CompletedTask;
        }

        public Task<bool> IsSlugAvailableAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
        {
            LastCheckedSlug = slug;
            if (AvailabilityThrows is not null)
                throw AvailabilityThrows;
            return Task.FromResult(SlugAvailable);
        }

        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(Profile);

        public Task<PractitionerProfileDto> CreateProfileAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> ActivateProfileAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> SetDisciplinesAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, IReadOnlyList<(string Name, string Category)> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> AddDisciplineAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string name, string category, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> RemoveDisciplineAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string name, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public IReadOnlyList<DisciplineTaxonomyEntry> GetDisciplineTaxonomy() => [];

        public Task<FlowOS.Modules.Practitioner.Application.Queries.PublicPractitionerProfileDto?> GetPublicProfileBySlugAsync(string slug, CancellationToken cancellationToken)
            => Task.FromResult<FlowOS.Modules.Practitioner.Application.Queries.PublicPractitionerProfileDto?>(null);

        public Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
        {
            SetLocationCalled = true;
            LastLocation = city;
            return Task.FromResult(Profile!);
        }

        public Task<PractitionerProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public bool SetBioCalled { get; private set; }

        public Task<PractitionerProfileDto> SetBioAsync(PlatformActorId actorId, string? bio, CancellationToken cancellationToken)
        {
            SetBioCalled = true;
            return Task.FromResult(Profile!);
        }

        public Task<PractitionerProfileDto> SetPracticeSinceAsync(PlatformActorId actorId, int? year, CancellationToken cancellationToken)
            => Task.FromResult(Profile!);
        public Task<PractitionerProfileDto> SetSocialLinksAsync(PlatformActorId actorId, IReadOnlyDictionary<SocialNetwork, string?> links, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> SetDefaultGalleryItemAsync(PlatformActorId actorId, string? itemRef, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Modules.Practitioner.Application.Queries.PracticeQualitiesDto?> GetPracticeQualitiesAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<FlowOS.Modules.Practitioner.Application.Queries.PracticeQualitiesDto?>(null);
    }
}
