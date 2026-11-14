// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

// DEC-406 (#10259) — making the wish, retrying it, recording how an attempt ended.
public sealed class MeetLinkRequestHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Actor = new(Guid.NewGuid());

    private readonly Repo _repo = new();
    private readonly FixedTime _time = new(Now);

    [Fact]
    public async Task Request_MakesOneWishPerClass_AndAnotherSubmitReturnsTheSame()
    {
        var handler = new RequestMeetLinkHandler(_repo, _time);
        var session = Guid.NewGuid();

        var first = await handler.HandleAsync(new RequestMeetLinkCommand(null, session, Actor), CancellationToken.None);
        var second = await handler.HandleAsync(new RequestMeetLinkCommand(null, session, Actor), CancellationToken.None);

        Assert.Same(first, second);
        Assert.Single(_repo.Items);
        Assert.Equal(MeetLinkRequestState.Pending, first.State);
    }

    [Fact]
    public async Task Request_KeepsTheTenantOfAStudioClass_AndTheTwoKindsDoNotCollide()
    {
        var handler = new RequestMeetLinkHandler(_repo, _time);
        var session = Guid.NewGuid();
        var tenant = TenantId.New();

        var studio = await handler.HandleAsync(new RequestMeetLinkCommand(tenant, session, Actor), CancellationToken.None);
        var studioLess = await handler.HandleAsync(new RequestMeetLinkCommand(null, session, Actor), CancellationToken.None);

        Assert.NotSame(studio, studioLess);
        Assert.Equal(tenant, studio.TenantId);
    }

    [Fact]
    public async Task Retry_OfAFailedWish_StartsItAgain_AndOfAMissingOneIsNotFound()
    {
        var request = MeetLinkRequest.Create(null, Guid.NewGuid(), Actor, Now);
        request.Fail("google_403", Now);
        _repo.Items.Add(request);
        var handler = new RetryMeetLinkHandler(_repo, _time);

        await handler.HandleAsync(new RetryMeetLinkCommand(null, request.SessionId), CancellationToken.None);
        Assert.Equal(MeetLinkRequestState.Pending, request.State);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(new RetryMeetLinkCommand(null, Guid.NewGuid()), CancellationToken.None));
        Assert.Equal("meet_link_request.not_found", ex.Message);
    }

    [Theory]
    [InlineData(MeetLinkAttemptOutcome.LinkSet, MeetLinkRequestState.Ready)]
    [InlineData(MeetLinkAttemptOutcome.Refused, MeetLinkRequestState.Failed)]
    [InlineData(MeetLinkAttemptOutcome.TryAgain, MeetLinkRequestState.Pending)]
    public async Task Record_MovesTheWishAsTheAttemptEnded(MeetLinkAttemptOutcome outcome, MeetLinkRequestState expected)
    {
        var request = MeetLinkRequest.Create(null, Guid.NewGuid(), Actor, Now);
        _repo.Items.Add(request);

        await new RecordMeetLinkAttemptHandler(_repo, _time)
            .HandleAsync(new RecordMeetLinkAttemptCommand(request.Id, null, request.SessionId, outcome, "why"), CancellationToken.None);

        Assert.Equal(expected, request.State);

        // A fulfilled wish is deleted (it held the actor's id and nothing else worth keeping); the others stay for the draft to read.
        Assert.Equal(outcome != MeetLinkAttemptOutcome.LinkSet, _repo.Items.Contains(request));
    }

    [Fact]
    public async Task Record_ForAWishAlreadySettled_OrAnotherId_ChangesNothing()
    {
        var request = MeetLinkRequest.Create(null, Guid.NewGuid(), Actor, Now);
        request.MarkReady(Now);
        _repo.Items.Add(request);
        var handler = new RecordMeetLinkAttemptHandler(_repo, _time);

        await handler.HandleAsync(new RecordMeetLinkAttemptCommand(request.Id, null, request.SessionId, MeetLinkAttemptOutcome.Refused, "late"), CancellationToken.None);
        await handler.HandleAsync(new RecordMeetLinkAttemptCommand(Guid.NewGuid(), null, request.SessionId, MeetLinkAttemptOutcome.Refused, "stranger"), CancellationToken.None);

        Assert.Equal(MeetLinkRequestState.Ready, request.State);
    }

    private sealed class Repo : IMeetLinkRequestRepository
    {
        public List<MeetLinkRequest> Items { get; } = [];

        public Task<MeetLinkRequest?> FindBySessionAsync(TenantId? tenantId, Guid sessionId, CancellationToken cancellationToken)
            => Task.FromResult(Items.FirstOrDefault(r => r.TenantId == tenantId && r.SessionId == sessionId));

        public Task<IReadOnlyList<MeetLinkRequest>> GetPendingAsync(int limit, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<MeetLinkRequest>>(Items.Where(r => r.State == MeetLinkRequestState.Pending).Take(limit).ToList());

        public Task AddAsync(MeetLinkRequest request, CancellationToken cancellationToken)
        {
            Items.Add(request);
            return Task.CompletedTask;
        }

        public Task RemoveAsync(MeetLinkRequest request, CancellationToken cancellationToken)
        {
            Items.Remove(request);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
