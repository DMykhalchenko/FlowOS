using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Relationships;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #6236 — SessionInterestDetail, the practitioner's sheet for a student's «I'd like a session at this time».
// Two keys, asked of the aggregate: «Підтвердити» and «Відхилити», each legal only from Open. Decline is
// Danger and two-step, and does not share «Назад»'s glyph (detail-sheet family law #3).
public sealed class SessionInterestDetailTests : FlowOSTestContext
{
    private static readonly PlatformActorId Practitioner = new(Guid.NewGuid());

    [Fact]
    [UkCulture]
    public void RendersState_StudentAsFocus_AndTheRequestedWindow()
    {
        var cut = RenderDetail(new FakeClient(), Item(studentName: "Анна", note: "Зранку зручніше"));

        // #6726 — the state is the sheet's one badge, the requested time a labelled fact.
        var badge = Assert.Single(cut.FindAll(".sid-badge"));
        Assert.Equal("Очікує вашої відповіді", badge.TextContent.Trim());
        Assert.Contains("sid-badge--wait", badge.ClassList);
        Assert.Equal("Анна", cut.Find(".sid-hero-title").TextContent.Trim());
        Assert.Equal("Бажаний час", cut.Find(".sid-row-tx").TextContent.Trim());
        Assert.Contains("15:00", cut.Find(".sid-row-rt").TextContent);
        Assert.Equal("Зранку зручніше", cut.Find(".sid-note").TextContent.Trim());
    }

    [Fact]
    [UkCulture]
    public void ANoteIsOmittedEntirely_WhenTheStudentLeftNone_NeverAnEmptyQuote()
    {
        var cut = RenderDetail(new FakeClient(), Item(note: null));

        Assert.Empty(cut.FindAll(".sid-note"));
    }

    [Fact]
    [UkCulture]
    public void TheStudioHint_IsALabelledFact_WhenItResolved()
    {
        var row = RenderDetail(new FakeClient(), Item(studioName: "Синтез")).FindAll(".sid-row")[2];

        Assert.Equal("Студія", row.QuerySelector(".sid-row-tx")!.TextContent.Trim());
        Assert.Equal("Синтез", row.QuerySelector(".sid-row-rt")!.TextContent.Trim());
    }

    // The control: a hint that did not resolve leaves no line at all, rather than a label with a hole in it.
    [Fact]
    public void TheStudioHint_IsAbsent_WhenItDidNotResolve() =>
        Assert.Equal(2, RenderDetail(new FakeClient(), Item(studioName: null)).FindAll(".sid-row").Count);

    // #6768 — the format the student chose is a labelled fact under the time, in the same words on both sides.
    [Theory]
    [UkCulture]
    [InlineData(SessionFormat.Individual, "Індивідуальне", false)]
    [InlineData(SessionFormat.Group, "Групове", false)]
    [InlineData(SessionFormat.Individual, "Індивідуальне", true)]
    [InlineData(SessionFormat.Group, "Групове", true)]
    public void TheFormat_IsALabelledFact_OnBothSides(SessionFormat format, string expected, bool asStudent)
    {
        var item = Item(format: format);
        var cut = asStudent ? RenderStudent(new FakeClient(), item) : RenderDetail(new FakeClient(), item);

        var row = cut.FindAll(".sid-row")[1];
        Assert.Equal("Формат", row.QuerySelector(".sid-row-tx")!.TextContent.Trim());
        Assert.Equal(expected, row.QuerySelector(".sid-row-rt")!.TextContent.Trim());
    }

    [Fact]
    [UkCulture]
    public void UnresolvedStudent_FallsBackToALabel_NeverAGuid()
    {
        var cut = RenderDetail(new FakeClient(), Item(studentName: null));

        Assert.Equal("Студент", cut.Find(".sid-hero-title").TextContent.Trim());
    }

    [Fact]
    public void AnOpenRequest_OffersBackAcknowledgeAndDecline_WithDeclineDangerAndNotSharingBacksGlyph()
    {
        var cut = RenderDetail(new FakeClient(), Item());
        var keys = Services.GetRequiredService<ShellDockState>().Current!.Keys!;

        Assert.Equal(3, keys.Count);
        var back = Assert.Single(keys, k => k.IconName == "back-arrow");
        var acknowledge = Assert.Single(keys, k => k.Kind == DockKeyKind.Primary);
        var decline = Assert.Single(keys, k => k.Kind == DockKeyKind.Danger);
        Assert.NotEqual(back.IconName, decline.IconName);
        Assert.True(acknowledge.Enabled);
        Assert.True(decline.Enabled);
        _ = cut;
    }

    // Asked of the aggregate: every transition is legal ONLY from Open, so a resolved request offers no acting
    // key — a key offered and then refused is the #2520 shape.
    [Theory]
    [InlineData(RequestStatus.Acknowledged)]
    [InlineData(RequestStatus.Declined)]
    [InlineData(RequestStatus.Withdrawn)]
    [InlineData(RequestStatus.Expired)]
    public void AResolvedRequest_OffersOnlyBack(RequestStatus status)
    {
        var cut = RenderDetail(new FakeClient(), Item(status: status));
        var keys = Services.GetRequiredService<ShellDockState>().Current!.Keys!;

        var only = Assert.Single(keys);
        Assert.Equal("back-arrow", only.IconName);
        Assert.Empty(cut.FindAll(".sid-explain"));
    }

    [Fact]
    public async Task Acknowledge_CallsTheClientAsThePractitioner_AndRaisesOnResolvedWithTheRequestId()
    {
        Guid? resolved = null;
        var client = new FakeClient();
        var item = Item();
        var cut = RenderDetail(client, item, onResolved: id => resolved = id);
        var dock = Services.GetRequiredService<ShellDockState>();

        await cut.InvokeAsync(() => Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary).OnClick.InvokeAsync());

        Assert.Equal([(Practitioner, item.Request.Id, "ack")], client.Calls);
        Assert.Equal(item.Request.Id, resolved);
    }

    // Two-step: the first tap ASKS and calls nothing; only the confirm key declines.
    [Fact]
    public async Task Decline_FirstTapOnlyAsks_TheConfirmKeyActs()
    {
        Guid? resolved = null;
        var client = new FakeClient();
        var item = Item();
        var cut = RenderDetail(client, item, onResolved: id => resolved = id);
        var dock = Services.GetRequiredService<ShellDockState>();

        await cut.InvokeAsync(() => Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Danger).OnClick.InvokeAsync());

        Assert.Empty(client.Calls);
        Assert.Null(resolved);
        var confirm = Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Danger);
        Assert.Equal("check", confirm.IconName);

        // While it asks, the acknowledge key is not offered: both are labelled «Підтвердити» and mean opposite
        // things, and a real click on the wrong one answered the request the practitioner meant to refuse
        // (found live, #6236). The dock is Back + the one Danger confirm — nothing Primary, no repeated label.
        Assert.Equal(2, dock.Current!.Keys!.Count);
        Assert.DoesNotContain(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary);
        Assert.Equal(dock.Current!.Keys!.Count, dock.Current!.Keys!.Select(k => k.Label).Distinct().Count());

        await cut.InvokeAsync(() => confirm.OnClick.InvokeAsync());

        Assert.Equal([(Practitioner, item.Request.Id, "decline")], client.Calls);
        Assert.Equal(item.Request.Id, resolved);
    }

    [Fact]
    public async Task ARefusedTransition_ShowsTheDomainReason_AndReEnablesTheDock()
    {
        var client = new FakeClient(refusal: "relationships.interest_request_not_open");
        var cut = RenderDetail(client, Item());
        var dock = Services.GetRequiredService<ShellDockState>();

        await cut.InvokeAsync(() => Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary).OnClick.InvokeAsync());

        Assert.Single(cut.FindAll(".flow-inline-message-error"));
        Assert.True(Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary).Enabled);
    }

    // ---- #6237: the student's reading of the same sheet -----------------------------------------------------

    [Fact]
    [UkCulture]
    public void Student_HeroNamesThePractitioner_AndTheStatusWordIsTheBadge()
    {
        var cut = RenderStudent(new FakeClient(), Item(practitionerName: "Купава Галаціон"));

        Assert.Equal("Купава Галаціон", cut.Find(".sid-hero-title").TextContent.Trim());
        Assert.Equal("Очікує відповіді", Assert.Single(cut.FindAll(".sid-badge")).TextContent.Trim());
        // The acknowledge note is the practitioner's decision to read, not the student's.
        Assert.Empty(cut.FindAll(".sid-explain"));
    }

    // Asked of the aggregate: Withdraw is legal only from Open, and Acknowledge/Decline belong to the other party.
    // Recorded: Primary, not Danger, no confirm step — retracting one's own unanswered ask forfeits nothing.
    [Fact]
    public void Student_OpenRequest_OffersBackAndWithdraw_AsPrimary_NeverAcknowledgeOrDecline()
    {
        RenderStudent(new FakeClient(), Item());
        var keys = Services.GetRequiredService<ShellDockState>().Current!.Keys!;

        Assert.Equal(2, keys.Count);
        Assert.Contains(keys, k => k.IconName == "back-arrow");
        var withdraw = Assert.Single(keys, k => k.Kind == DockKeyKind.Primary);
        Assert.Equal("Withdraw", withdraw.Label);
        Assert.DoesNotContain(keys, k => k.Kind == DockKeyKind.Danger);
    }

    [Theory]
    [InlineData(RequestStatus.Acknowledged)]
    [InlineData(RequestStatus.Declined)]
    [InlineData(RequestStatus.Withdrawn)]
    [InlineData(RequestStatus.Expired)]
    public void Student_ResolvedRequest_OffersOnlyBack(RequestStatus status)
    {
        RenderStudent(new FakeClient(), Item(status: status));
        var keys = Services.GetRequiredService<ShellDockState>().Current!.Keys!;

        Assert.Equal("back-arrow", Assert.Single(keys).IconName);
    }

    [Fact]
    public async Task Student_Withdraw_CallsTheClientAsTheStudent_AndRaisesOnResolved()
    {
        Guid? resolved = null;
        var client = new FakeClient();
        var item = Item();
        var cut = RenderStudent(client, item, onResolved: id => resolved = id);
        var dock = Services.GetRequiredService<ShellDockState>();

        await cut.InvokeAsync(() => Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary).OnClick.InvokeAsync());

        Assert.Equal([(Practitioner, item.Request.Id, "withdraw")], client.Calls);
        Assert.Equal(item.Request.Id, resolved);
    }

    [Fact]
    public async Task Student_ARefusedWithdraw_ShowsTheDomainReason_AndReEnablesTheDock()
    {
        var cut = RenderStudent(new FakeClient(refusal: "relationships.interest_request_not_open"), Item());
        var dock = Services.GetRequiredService<ShellDockState>();

        await cut.InvokeAsync(() => Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary).OnClick.InvokeAsync());

        Assert.Single(cut.FindAll(".flow-inline-message-error"));
        Assert.True(Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary).Enabled);
    }

    private IRenderedComponent<SessionInterestDetail> RenderStudent(
        FakeClient client, SessionInterestFeedItem? item = null, Action<Guid>? onResolved = null)
    {
        Services.AddScoped<ISessionInterestClient>(_ => client);
        Services.AddSingleton(Studio);

        return Render<SessionInterestDetail>(p => p
            .Add(c => c.Request, (item ?? Item()) with { Side = SessionInterestSide.Student })
            .Add(c => c.Side, SessionInterestSide.Student)
            .Add(c => c.ActorId, Practitioner)
            .Add(c => c.OnResolved, (Guid id) => onResolved?.Invoke(id)));
    }

    private IRenderedComponent<SessionInterestDetail> RenderDetail(
        FakeClient client, SessionInterestFeedItem? item = null, Action<Guid>? onResolved = null)
    {
        Services.AddScoped<ISessionInterestClient>(_ => client);
        Services.AddSingleton(Studio);

        return Render<SessionInterestDetail>(p => p
            .Add(c => c.Request, item ?? Item())
            .Add(c => c.ActorId, Practitioner)
            .Add(c => c.OnResolved, (Guid id) => onResolved?.Invoke(id)));
    }

    private static readonly StudioTime Studio = new(new ConfigurationBuilder().Build());

    // 12:00Z is 15:00 on the studio's clock in September (Kyiv +3) — the frame the sheet must render in.
    private static SessionInterestFeedItem Item(
        string? studentName = "Анна", string? note = null, string? studioName = null, RequestStatus status = RequestStatus.Open,
        string? practitionerName = "Практик Один", SessionFormat format = SessionInterestRequest.DefaultFormat) =>
        new(new SessionInterestInboxRow(
                new SessionInterestRequestDto(
                    Guid.NewGuid(), PlatformActorId.New(), Practitioner,
                    new DateTimeOffset(DateTimeOffset.UtcNow.Year + 1, 9, 15, 12, 0, 0, TimeSpan.Zero), format, note,
                    StudioHintId: studioName is null ? null : Guid.NewGuid(), status, DateTimeOffset.UtcNow.AddHours(-1), ResolvedAtUtc: null),
                studentName, studioName, practitionerName),
            Studio);

    private sealed class FakeClient(string? refusal = null) : ISessionInterestClient
    {
        public List<(PlatformActorId Actor, Guid Id, string Kind)> Calls { get; } = [];

        public Task AcknowledgeAsync(PlatformActorId practitionerId, SessionInterestRequestId requestId, CancellationToken cancellationToken)
            => Answer(practitionerId, requestId, "ack");

        public Task DeclineAsync(PlatformActorId practitionerId, SessionInterestRequestId requestId, CancellationToken cancellationToken)
            => Answer(practitionerId, requestId, "decline");

        private Task Answer(PlatformActorId actor, SessionInterestRequestId id, string kind)
        {
            if (refusal is not null)
                throw new InvalidOperationException(refusal);

            Calls.Add((actor, id.Value, kind));
            return Task.CompletedTask;
        }

        public Task WithdrawAsync(PlatformActorId studentId, SessionInterestRequestId requestId, CancellationToken cancellationToken)
            => Answer(studentId, requestId, "withdraw");

        public Task<IReadOnlyList<SessionInterestInboxRow>> GetOwnAsync(PlatformActorId studentId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<SessionInterestInboxRow>> GetInboxAsync(PlatformActorId practitionerId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<SessionInterestRequestId> RequestAsync(
            PlatformActorId studentId, PlatformActorId practitionerId, DateTimeOffset windowStartsAt, SessionFormat format, string? note,
            TenantId? studioHint, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
