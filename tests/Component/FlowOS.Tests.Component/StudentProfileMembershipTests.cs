using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Memberships;
using FlowOS.Web.Profile;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// #2903 — /me/membership folded onto the profile: a membership is a fact, not an event, so it renders
// as a Static AssistRow (the fact row, component-canon §6a), not a feed row. Three states matter, and
// they are NOT the same: an active membership is a fact row; genuinely-none is a navigable «find a
// studio» row into Discover; a query FAILURE renders NOTHING rather than lying with the empty
// affordance (spec.md — degrade, don't blank). The last is the one a screenshot pass would miss.
public sealed class StudentProfileMembershipTests : FlowOSTestContext
{
    private readonly PlatformActorId _actorId = new(Guid.NewGuid());
    private readonly Guid _identityUserId = Guid.NewGuid();
    private readonly FakeMembershipClient _memberships = new();

    public StudentProfileMembershipTests()
    {
        Services.AddSingleton<IProfileHeroClient>(new FakeProfileHeroClient());
        Services.AddSingleton<IStudentClient>(new FakeStudentClient());
        Services.AddSingleton<IPersonAvatarClient>(new FakePersonAvatarClient());
        Services.AddSingleton<IStudentMembershipClient>(_memberships);
    }

    [Fact]
    public void ActiveMembership_RendersStaticFactRow_NotADiscoverLink()
    {
        _memberships.Result =
        [
            new StudioMembershipDto(Guid.NewGuid(), "Studio Syntez",
                new MembershipDto(Guid.NewGuid(), Guid.NewGuid(), "Unlimited", 8, "Active",
                    DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(30))),
        ];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".asr--fact")));
        Assert.Contains("Studio Syntez", cut.Markup);
        Assert.Contains("Unlimited", cut.Markup);
        // A fact row offers nothing to press — no Discover escape hatch when a membership is present.
        Assert.Empty(cut.FindAll("a.asr[href='/discover']"));
    }

    [Fact]
    public void NoMembership_RendersNavigableDiscoverRow_NotAFactRow()
    {
        _memberships.Result = [];

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            var link = cut.Find("a.asr[href='/discover']");
            Assert.NotNull(link);
        });
        // The empty affordance is a real navigable row, never a Static fact row.
        Assert.Empty(cut.FindAll(".asr--fact"));
    }

    [Fact]
    public void MembershipQueryFails_RendersNoMembershipRowAtAll()
    {
        _memberships.Throws = new TimeoutException("simulated membership-query failure");

        var cut = RenderPage();

        // The hero must still render (the failure is contained), and NO membership row of either kind
        // appears — not the fact row, not the misleading «find a studio» empty affordance.
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pf-hero")));
        Assert.Empty(cut.FindAll(".asr--fact"));
        Assert.Empty(cut.FindAll("a.asr[href='/discover']"));
    }

    // #2905 — the student profile is a pure identity hero: the attended-classes stream lives in
    // «Актуальне», so the profile shows ONE «Всі заняття →» link-row into /me/feed, NOT a duplicate
    // ProfileEventRow list. Guards against a revert re-hanging the event list on the profile.
    [Fact]
    public void StudentProfile_ShowsAllClassesLinkRow_NotAProfileEventRowList()
    {
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pf-hero")));
        Assert.NotNull(cut.Find("a.asr[href='/me/feed']"));
        // No ProfileEventRow (.per) list and no retired «Останні заняття» empty line on the student page.
        Assert.Empty(cut.FindAll(".per"));
        Assert.Empty(cut.FindAll(".pf-list-empty"));
    }

    // #3961 — the identifier the page hands the client. It passed ClaimTypes.NameIdentifier, an ASP.NET
    // Identity user id, while a Membership is stored under a CRM ClientId; the list came back empty for
    // every student who held one. The client now takes a PlatformActorId and resolves the CRM clients
    // itself, so the page's only job is to hand over the actor — this asserts it hands over that one.
    [Fact]
    public void AsksForTheActor_NotTheIdentityUserId()
    {
        // Not vacuous: if the two ids coincided, asserting one would silently assert the other.
        Assert.NotEqual(_actorId.Value, _identityUserId);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotNull(_memberships.AskedFor));
        Assert.Equal(_actorId, _memberships.AskedFor);
    }

    // Release.Shell.NoActiveRole (22j / 22q, #8337): no approved board draws this page, so with the flag on the route leads to «Акаунт». The positive half: with the flag
    // OFF the same render keeps the page and does not move (every test above renders it).
    [Fact]
    public void WithNoActiveRoleOn_TheRouteLeadsToTheAccountScreen()
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.ShellNoActiveRole));

        var cut = RenderPage();

        Assert.EndsWith("/me/account", Services.GetRequiredService<NavigationManager>().Uri);
        Assert.Empty(cut.FindAll(".asr--fact"));
    }

    [Fact]
    public void WithNoActiveRoleOff_ThePageStaysWhereItIs()
    {
        _memberships.Result = [];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("a.asr[href='/discover']")));
        Assert.DoesNotContain("/me/account", Services.GetRequiredService<NavigationManager>().Uri);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, _actorId.Value.ToString()),
            // #3961 — deliberately DIFFERENT from the actor claim. In production these two carry the same
            // value (FlowOsUserClaimsPrincipalFactory emits platform_actor_id as user.Id), which is exactly
            // why the defect was invisible to a fixture that let them coincide: the page keyed the fetch on
            // this claim, and either id would have looked equally plausible. Keeping them apart here is what
            // lets AsksForTheActor_NotTheIdentityUserId below actually be able to fail.
            new Claim(ClaimTypes.NameIdentifier, _identityUserId.ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<StudentProfilePage>());
    }

    private sealed class FakeMembershipClient : IStudentMembershipClient
    {
        public IReadOnlyList<StudioMembershipDto> Result { get; set; } = [];
        public Exception? Throws { get; set; }

        public PlatformActorId? AskedFor { get; private set; }

        public Task<IReadOnlyList<StudioMembershipDto>> GetActiveMembershipsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        {
            AskedFor = actorId;
            if (Throws is { } ex) throw ex;
            return Task.FromResult(Result);
        }
    }

    private sealed class FakeProfileHeroClient : IProfileHeroClient
    {
        public Task<ProfileHeroDto?> GetStudentHeroAsync(PlatformActorId actorId, CancellationToken ct) =>
            Task.FromResult<ProfileHeroDto?>(new ProfileHeroDto(
                DisplayName: "Ivan Les", Location: null, Bio: null, PracticeYears: null, ClassCount: 0,
                ShowPracticeTime: false, ShowGallery: false, GalleryRefs: [], AvatarRef: null,
                DisciplineNames: [], PrimaryElement: "water", AuraWeights: new Dictionary<string, double>(),
                IsHost: false, Slug: null, AttendedEvents: [], TaughtEvents: [], Halls: []));

        public Task<ProfileHeroDto?> GetPractitionerHeroAsync(PlatformActorId actorId, bool isHost, Guid? hostTenantId, bool isTeacher, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class FakeStudentClient : IStudentClient
    {
        public Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<StudentProfileDto> SetDisciplinePreferencesAsync(PlatformActorId actorId, string displayName, IReadOnlyList<string> disciplines, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<StudentProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<StudentProfileDto> SetTeacherContactDisclosureAsync(PlatformActorId actorId, TeacherContactDisclosureKind kind, string? rawValue, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class FakePersonAvatarClient : IPersonAvatarClient
    {
        public Task<string> SetAsync(PlatformActorId actorId, string contentType, Stream stream, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<string?> GetAsync(PlatformActorId actorId, CancellationToken ct) =>
            Task.FromResult<string?>(null);
        public Task<IReadOnlyDictionary<Guid, string>> GetManyAsync(IReadOnlyCollection<PlatformActorId> actorIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>());
        public Task ClearAsync(PlatformActorId actorId, CancellationToken ct) => Task.CompletedTask;
    }
}
