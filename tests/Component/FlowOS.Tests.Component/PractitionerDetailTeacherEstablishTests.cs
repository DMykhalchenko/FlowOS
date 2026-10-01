// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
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

    private static PractitionerFeedItemDto Row(Guid actorId) => new(
        actorId, "Олена", AvatarRef: null, Disciplines: ["Hatha"], Element: "Wood",
        City: "Київ", Classes: [], ProfileCreatedUtc: DateTimeOffset.UtcNow.AddDays(-30),
        SubLine: "Поки без занять", ProfileId: null, CollaborationStatus: null);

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

        public Task<IReadOnlyList<TeacherChannelRowDto>> GetOpenChannelTeachersAsync(PlatformActorId studentId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<TeacherChannelRowDto>>([]);

        public Task RevokeChannelAsync(PlatformActorId studentId, PlatformActorId teacherId, CancellationToken cancellationToken)
            => Task.CompletedTask;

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

    // #6659 — «Стежити» is a small inline hero button, not a dock key.
    [Fact]
    public void ActorViewer_FollowIsInlineHeroButton_NotADockKey()
    {
        Services.AddScoped<ITeacherStudentEdgeClient>(_ => new FakeTeacherStudentEdgeClient());

        var cut = RenderDetail(Row(Guid.NewGuid()), viewerIsTeacher: false);

        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.DoesNotContain(dock.Current!.Keys!, k => k.Label == "Follow");
        Assert.Equal("Follow", cut.Find(".prd-hero .prd-follow").TextContent.Trim());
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
