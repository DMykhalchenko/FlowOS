// SPDX-License-Identifier: Apache-2.0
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

// #12537 — the «… · запит» row of «Потребує дії» opens SessionRequestSheet over the page. After «Підтвердити» the sheet stays open and has no «Назад»
// (board FeedInterestSheetAck), so it is closed by the scrim, Escape or a swipe — and that close is the answer: the row must leave the list (board
// ActualSeekRequest: the row stays until answered). On prod it stayed and reopened as «Цей запит уже не чекає відповіді».
public sealed class SessionRequestSheetTests : FlowOSTestContext
{
    private static readonly PlatformActorId Practitioner = new(Guid.NewGuid());
    private static readonly StudioTime Studio = new(new ConfigurationBuilder().Build());

    [Fact]
    public async Task ClosingAfterAcknowledge_IsTheAnswer_NotAPlainClose()
    {
        var request = Row();
        var (cut, outcome) = RenderSheet(new InboxClient([request]), request.Request.Id);
        var dock = Services.GetRequiredService<ShellDockState>();

        await cut.InvokeAsync(() => Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary).OnClick.InvokeAsync());
        await cut.InvokeAsync(() => cut.Find(".fsh-scrim").Click());

        Assert.Equal((Answered: 1, Closed: 0), (outcome.Answered, outcome.Closed));
    }

    // The control: closing a request nobody answered is a plain close, and the row stays.
    [Fact]
    public async Task ClosingWithoutAnAnswer_IsAPlainClose()
    {
        var request = Row();
        var (cut, outcome) = RenderSheet(new InboxClient([request]), request.Request.Id);

        await cut.InvokeAsync(() => cut.Find(".fsh-scrim").Click());

        Assert.Equal((Answered: 0, Closed: 1), (outcome.Answered, outcome.Closed));
    }

    // A row the open inbox no longer holds was answered elsewhere: closing the «gone» sheet drops it, so it cannot reopen as gone again.
    [Fact]
    public async Task ClosingAGoneRequest_DropsTheRow()
    {
        var (cut, outcome) = RenderSheet(new InboxClient([]), Guid.NewGuid());

        Assert.NotNull(cut.Find("[data-testid=session-request-gone]"));
        await cut.InvokeAsync(() => cut.Find(".fsh-scrim").Click());

        Assert.Equal((Answered: 1, Closed: 0), (outcome.Answered, outcome.Closed));
    }

    // A failed read is not «gone»: the teacher's open request must not vanish from the list because the inbox could not be read once.
    [Fact]
    public async Task ClosingAfterAFailedRead_KeepsTheRow()
    {
        var (cut, outcome) = RenderSheet(new InboxClient(null), Guid.NewGuid());

        await cut.InvokeAsync(() => cut.Find(".fsh-scrim").Click());

        Assert.Equal((Answered: 0, Closed: 1), (outcome.Answered, outcome.Closed));
    }

    private (IRenderedComponent<SessionRequestSheet> Cut, Outcome Outcome) RenderSheet(InboxClient client, Guid requestId)
    {
        Services.AddScoped<ISessionInterestClient>(_ => client);
        Services.AddSingleton(Studio);
        var outcome = new Outcome();

        var cut = Render<SessionRequestSheet>(p => p
            .Add(c => c.Actor, Practitioner)
            .Add(c => c.RequestId, requestId)
            .Add(c => c.OnAnswered, () => outcome.Answered++)
            .Add(c => c.OnClose, () => outcome.Closed++));
        return (cut, outcome);
    }

    private static SessionInterestInboxRow Row() =>
        new(
            new SessionInterestRequestDto(
                Guid.NewGuid(), PlatformActorId.New(), Practitioner,
                new DateTimeOffset(2099, 9, 15, 12, 0, 0, TimeSpan.Zero), SessionInterestRequest.DefaultFormat, Note: null,
                StudioHintId: null, RequestStatus.Open, new DateTimeOffset(2099, 9, 1, 12, 0, 0, TimeSpan.Zero), ResolvedAtUtc: null, LinkedSessionId: null,
                When: new SeekWhen(SeekDays.Wednesday, PartsOfDay.None, new TimeOnly(15, 0))),
            "Анна", StudioName: null, "Практик Один");

    private sealed class Outcome
    {
        public int Answered { get; set; }

        public int Closed { get; set; }
    }

    // `rows` null makes the read fail, as an unreachable inbox would.
    private sealed class InboxClient(IReadOnlyList<SessionInterestInboxRow>? rows) : ISessionInterestClient
    {
        public Task<IReadOnlyList<SessionInterestInboxRow>> GetInboxAsync(PlatformActorId practitionerId, CancellationToken cancellationToken) =>
            rows is null ? throw new InvalidOperationException("inbox unreadable") : Task.FromResult(rows);

        public Task AcknowledgeAsync(PlatformActorId practitionerId, SessionInterestRequestId requestId, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task DeclineAsync(PlatformActorId practitionerId, SessionInterestRequestId requestId, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task WithdrawAsync(PlatformActorId studentId, SessionInterestRequestId requestId, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<IReadOnlyList<SessionInterestInboxRow>> GetOwnAsync(PlatformActorId studentId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<SessionInterestRequestId> RequestAsync(
            PlatformActorId studentId, PlatformActorId practitionerId, DateTimeOffset windowStartsAt, SessionFormat format, string? note,
            TenantId? studioHint, string? discipline, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task LinkSessionAsync(PlatformActorId practitionerId, SessionInterestRequestId requestId, Guid sessionId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
