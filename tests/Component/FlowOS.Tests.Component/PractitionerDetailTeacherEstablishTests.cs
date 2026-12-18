// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Relationships;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #4953 — DEC-123 point 2's named-exception establisher: a teacher, browsing Discover in their Teacher
// facet, may establish a TeacherStudentEdge by hand (GetStudentsForTeacherHandler is the idempotency gate
// behind this key — see PractitionerDetail.razor's LoadStudentStateAsync).
public sealed class PractitionerDetailTeacherEstablishTests : FlowOSTestContext
{
    private static readonly Guid TeacherActorId = Guid.NewGuid();

    private static PractitionerFeedItemDto Row(Guid actorId, string slug = "", IReadOnlyList<SocialLinkDto>? socials = null) => new(
        actorId, "Олена", AvatarRef: null, Disciplines: ["Hatha"], Element: "Wood",
        City: "Київ", Classes: [], ProfileCreatedUtc: DateTimeOffset.UtcNow.AddDays(-30),
        SubLine: "Поки без занять", ProfileId: null, CollaborationStatus: null, Slug: slug, SocialLinks: socials);

    private sealed class FakeTeacherStudentEdgeClient(
        bool alreadyStudent = false, Action<PlatformActorId, PlatformActorId>? onEstablish = null)
        : ITeacherStudentEdgeClient
    {
        public Task EstablishAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken)
        {
            onEstablish?.Invoke(teacherId, studentId);
            return Task.CompletedTask;
        }

        public Task SeverAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task<IReadOnlyList<PlatformActorId>> GetStudentsAsync(PlatformActorId teacherId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PlatformActorId>>(alreadyStudent ? [new PlatformActorId(_lastRowActorId)] : []);



        public Task<bool> HasOpenChannelAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken)
            => Task.FromResult(true);

        // Set by the test right before render — GetStudentsAsync only needs to answer for the one row
        // under test, and the row's actor id is not known when this fake is constructed above the row.
        public Guid _lastRowActorId;
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderDetail(
        PractitionerFeedItemDto row, bool viewerIsTeacher = true)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, TeacherActorId.ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<PractitionerDetail>(cp => cp
                .Add(c => c.Practitioner, row)
                .Add(c => c.ViewerIsTeacher, viewerIsTeacher)));
    }

    [Fact]
    public void ViewerIsTeacher_NotYetAStudent_OffersMakeStudent()
    {
        var row = Row(Guid.NewGuid());
        Services.AddScoped<ITeacherStudentEdgeClient>(_ => new FakeTeacherStudentEdgeClient());

        RenderDetail(row);

        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.Contains(dock.Current!.Keys!, k => k.Label == "Add as student" && k.Enabled);
    }

    // #13168 — a refused «Зробити учнем» is a sentence, never its code.
    [Fact]
    public async Task ARefusedMakeStudent_SaysASentence_NeverTheCode()
    {
        Services.AddScoped<ITeacherStudentEdgeClient>(_ => new FakeTeacherStudentEdgeClient(
            onEstablish: (_, _) => throw new InvalidOperationException("relationships.no_such_code")));
        var cut = RenderDetail(Row(Guid.NewGuid()));
        var key = Services.GetRequiredService<ShellDockState>().Current!.Keys!.Single(k => k.Label == "Add as student");

        await cut.InvokeAsync(() => key.OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal("Something went wrong. Please try again.", cut.Find(".flow-inline-message-error").TextContent.Trim()));
        Assert.DoesNotContain("relationships.", cut.Markup);
    }

    // #6659 — the dock key is a one-word «Запросити» (en «Invite»), not «Запросити на заняття»: the sheet
    // body already says what is being requested, and the dock key is a short verb.
    [Fact]
    public void ActorViewer_RequestSessionKey_IsOneWordInvite()
    {
        Services.AddScoped<ITeacherStudentEdgeClient>(_ => new FakeTeacherStudentEdgeClient());

        RenderDetail(Row(Guid.NewGuid()), viewerIsTeacher: false);

        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.Contains(dock.Current!.Keys!, k => k.Label == "Invite" && k.Enabled);
        Assert.DoesNotContain(dock.Current!.Keys!, k => k.Label == "Request a session");
    }

    // #6768 — the «Запросити» step offers the format (individual / group) in the existing OptionPicker, with
    // the default preselected so a value is always chosen.
    [Fact]
    public async Task ActorViewer_RequestStep_OffersTheFormat_WithTheDefaultPreselected()
    {
        Services.AddScoped<ITeacherStudentEdgeClient>(_ => new FakeTeacherStudentEdgeClient());
        var cut = RenderDetail(Row(Guid.NewGuid()), viewerIsTeacher: false);
        var dock = Services.GetRequiredService<ShellDockState>();

        await cut.InvokeAsync(() => Assert.Single(dock.Current!.Keys!, k => k.Label == "Invite").OnClick.InvokeAsync());

        var formats = cut.FindAll(".prd-request .opt-chip");
        Assert.Equal(["Individual", "Group"], formats.Select(f => f.TextContent.Trim()));
        Assert.Equal("true", formats[0].GetAttribute("aria-checked"));

        await formats[1].ClickAsync(new());

        Assert.Equal("true", cut.FindAll(".prd-request .opt-chip")[1].GetAttribute("aria-checked"));
    }

    // #6839 — «Стежити» is a key of the group below the bio, not a dock key and no longer in the hero.
    [Fact]
    public void ActorViewer_FollowIsAKeyBelowTheBio_NotADockKey_NotInTheHero()
    {
        Services.AddScoped<ITeacherStudentEdgeClient>(_ => new FakeTeacherStudentEdgeClient());

        var cut = RenderDetail(Row(Guid.NewGuid()), viewerIsTeacher: false);

        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.DoesNotContain(dock.Current!.Keys!, k => k.Label == "Add to favorites");
        Assert.Empty(cut.FindAll(".prd-hero .prd-follow"));
        var follow = Assert.Single(cut.FindAll(".prd-follow"));
        Assert.Equal("Add to favorites", follow.TextContent.Trim());
        Assert.Equal("false", follow.GetAttribute("aria-pressed"));
    }

    // #6839 — with a profile to view AND a follow to make, the two keys form ONE group (a FlowPlate), each
    // exactly once, «Переглянути» first.
    [Fact]
    public void ActorViewer_WithSlug_ViewAndFollowAreOneKeyGroup_EachOnce()
    {
        Services.AddScoped<ITeacherStudentEdgeClient>(_ => new FakeTeacherStudentEdgeClient());

        var cut = RenderDetail(Row(Guid.NewGuid(), slug: "olena"), viewerIsTeacher: false);

        var group = Assert.Single(cut.FindAll(".prd-keys"));
        Assert.Equal("toolbar", group.GetAttribute("role"));
        Assert.Equal(
            ["View", "Add to favorites"],
            group.QuerySelectorAll(".prd-key").Select(k => k.TextContent.Trim()));
        Assert.Single(cut.FindAll(".prd-key-link"));
        Assert.Single(cut.FindAll(".prd-follow"));
        Assert.Empty(cut.FindAll(".prd-keys-solo"));
    }

    // #7218 — one group: the page, the practitioner's networks, then the heart; the heart is pinned so it never folds.
    [Fact]
    public void ActorViewer_WithSocials_KeyGroupIsPageThenNetworksThenBell()
    {
        Services.AddScoped<ITeacherStudentEdgeClient>(_ => new FakeTeacherStudentEdgeClient());
        SocialLinkDto[] socials = [new("Instagram", "https://instagram.com/olena"), new("Telegram", "https://t.me/olena")];

        var cut = RenderDetail(Row(Guid.NewGuid(), slug: "olena", socials: socials), viewerIsTeacher: false);

        var keys = Assert.Single(cut.FindAll(".prd-keys")).QuerySelectorAll("[data-key]:not([data-key-toggle])").ToList();
        Assert.Equal(4, keys.Count);
        Assert.Contains("prd-key-link", keys[0].ClassName);
        Assert.All(keys.Skip(1).Take(2), k => Assert.Contains("prd-key-social", k.ClassName));
        Assert.Equal("https://instagram.com/olena", keys[1].GetAttribute("href"));
        Assert.Contains("prd-follow", keys[3].ClassName);
        Assert.NotNull(keys[3].GetAttribute("data-key-pinned"));
        Assert.NotNull(cut.Find(".prd-keys [data-key-toggle]"));
        // Review (#7222): when the row collapses its captions a key must keep its accessible name.
        Assert.All(keys, k => Assert.False(string.IsNullOrWhiteSpace(k.GetAttribute("aria-label"))));
    }

    // The review's catch: a lone network (no slug, no follow for a studio viewer) is the solo key, not dropped.
    [Fact]
    public void StudioViewer_WithOneNetworkAndNoSlug_RendersThatNetworkAsTheSoloKey()
    {
        var cut = Render<PractitionerDetail>(p => p
            .Add(c => c.Practitioner, Row(Guid.NewGuid(), socials: [new("Instagram", "https://instagram.com/olena")]))
            .Add(c => c.StudioTenantId, new TenantId(Guid.NewGuid())));

        Assert.Empty(cut.FindAll(".prd-keys"));
        Assert.Equal("https://instagram.com/olena", Assert.Single(cut.FindAll(".prd-keys-solo .prd-key-social")).GetAttribute("href"));
    }

    // A lone key is §3's solo action, never a plate of one.
    [Fact]
    public void ActorViewer_WithoutSlug_FollowIsTheSoloKey()
    {
        Services.AddScoped<ITeacherStudentEdgeClient>(_ => new FakeTeacherStudentEdgeClient());

        var cut = RenderDetail(Row(Guid.NewGuid()), viewerIsTeacher: false);

        Assert.Empty(cut.FindAll(".prd-keys"));
        Assert.Single(cut.FindAll(".prd-keys-solo .prd-follow"));
    }

    [Fact]
    public void ViewerIsNotTeacher_NeverOffersMakeStudent()
    {
        var row = Row(Guid.NewGuid());
        Services.AddScoped<ITeacherStudentEdgeClient>(_ => new FakeTeacherStudentEdgeClient());

        RenderDetail(row, viewerIsTeacher: false);

        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.DoesNotContain(dock.Current!.Keys!, k => k.Label == "Add as student");
    }

    [Fact]
    public void OwnRow_NeverOffersMakeStudent()
    {
        // EDGE-001: TeacherStudentEdge.Open() refuses teacher == student. Keys = the guards — the key
        // must never be offered on the viewer's own row in the first place.
        var row = Row(TeacherActorId);
        Services.AddScoped<ITeacherStudentEdgeClient>(_ => new FakeTeacherStudentEdgeClient());

        RenderDetail(row);

        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.DoesNotContain(dock.Current!.Keys!, k => k.Label == "Add as student");
    }

    [Fact]
    public void AlreadyAStudent_DockIsDisabled_NotMakeStudentAgain()
    {
        var row = Row(Guid.NewGuid());
        var fake = new FakeTeacherStudentEdgeClient(alreadyStudent: true) { _lastRowActorId = row.ActorId };
        Services.AddScoped<ITeacherStudentEdgeClient>(_ => fake);

        RenderDetail(row);

        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.DoesNotContain(dock.Current!.Keys!, k => k.Label == "Add as student");
        Assert.Contains(dock.Current!.Keys!, k => k.Label == "Student" && !k.Enabled);
    }

    [Fact]
    public async Task MakeStudentKey_CallsEstablish_WithTeacherAndRowActor()
    {
        var row = Row(Guid.NewGuid());
        PlatformActorId? calledTeacher = null;
        PlatformActorId? calledStudent = null;
        Services.AddScoped<ITeacherStudentEdgeClient>(_ => new FakeTeacherStudentEdgeClient(
            onEstablish: (t, s) => { calledTeacher = t; calledStudent = s; }));

        var cut = RenderDetail(row);

        var dock = Services.GetRequiredService<ShellDockState>();
        var key = Assert.Single(dock.Current!.Keys!, k => k.Label == "Add as student");
        await cut.InvokeAsync(() => key.OnClick.InvokeAsync());

        Assert.Equal(TeacherActorId, calledTeacher!.Value.Value);
        Assert.Equal(row.ActorId, calledStudent!.Value.Value);
    }
}
