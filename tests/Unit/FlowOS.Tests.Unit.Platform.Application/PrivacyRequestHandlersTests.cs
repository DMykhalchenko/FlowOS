using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public class PrivacyRequestHandlersTests
{
    [Fact]
    public async Task RequestDataExport_CreatesRequest_WhenNoneIsPending()
    {
        var repository = new FakePrivacyRequestRepository();
        var handler = new RequestDataExportHandler(repository);
        var actorId = PlatformActorId.New();

        await handler.HandleAsync(new RequestDataExportCommand(actorId), CancellationToken.None);

        var requests = await repository.GetAllByActorAsync(actorId, CancellationToken.None);
        var request = Assert.Single(requests);
        Assert.Equal("DataExport", request.RequestType.ToString());
    }

    [Fact]
    public async Task RequestDataExport_ThrowsAlreadyPending_WhenOneIsAlreadyRequested()
    {
        var repository = new FakePrivacyRequestRepository();
        var handler = new RequestDataExportHandler(repository);
        var actorId = PlatformActorId.New();
        await handler.HandleAsync(new RequestDataExportCommand(actorId), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new RequestDataExportCommand(actorId), CancellationToken.None));

        Assert.Equal("privacy.request_already_pending", ex.Message);
    }

    [Fact]
    public async Task RequestAccountDeletion_CreatesRequest_WhenNoneIsPending()
    {
        var repository = new FakePrivacyRequestRepository();
        var handler = new RequestAccountDeletionHandler(repository);
        var actorId = PlatformActorId.New();

        await handler.HandleAsync(new RequestAccountDeletionCommand(actorId), CancellationToken.None);

        var requests = await repository.GetAllByActorAsync(actorId, CancellationToken.None);
        var request = Assert.Single(requests);
        Assert.Equal("AccountDeletion", request.RequestType.ToString());
    }

    [Fact]
    public async Task RequestAccountDeletion_ThrowsAlreadyPending_WhenOneIsAlreadyRequested()
    {
        var repository = new FakePrivacyRequestRepository();
        var handler = new RequestAccountDeletionHandler(repository);
        var actorId = PlatformActorId.New();
        await handler.HandleAsync(new RequestAccountDeletionCommand(actorId), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new RequestAccountDeletionCommand(actorId), CancellationToken.None));

        Assert.Equal("privacy.request_already_pending", ex.Message);
    }

    [Fact]
    public async Task RequestDataExport_AndRequestAccountDeletion_AreIndependent()
    {
        var repository = new FakePrivacyRequestRepository();
        var actorId = PlatformActorId.New();
        await new RequestDataExportHandler(repository).HandleAsync(new RequestDataExportCommand(actorId), CancellationToken.None);

        // A pending export request must not block a deletion request for the same actor.
        await new RequestAccountDeletionHandler(repository).HandleAsync(new RequestAccountDeletionCommand(actorId), CancellationToken.None);

        var requests = await repository.GetAllByActorAsync(actorId, CancellationToken.None);
        Assert.Equal(2, requests.Count);
    }

    // #10541 (DEC-303 item 1) — a correction can be filed once at a time, and does not block an export or a deletion of the same person.
    [Fact]
    public async Task RequestDataCorrection_CreatesRequest_OnceAtATime_AndIsIndependentOfTheOtherTypes()
    {
        var repository = new FakePrivacyRequestRepository();
        var handler = new RequestDataCorrectionHandler(repository, TimeProvider.System);
        var actorId = PlatformActorId.New();
        await new RequestDataExportHandler(repository).HandleAsync(new RequestDataExportCommand(actorId), CancellationToken.None);

        await handler.HandleAsync(new RequestDataCorrectionCommand(actorId), CancellationToken.None);

        var requests = await repository.GetAllByActorAsync(actorId, CancellationToken.None);
        Assert.Equal(2, requests.Count);
        Assert.Contains(requests, r => r.RequestType.ToString() == "DataCorrection");
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new RequestDataCorrectionCommand(actorId), CancellationToken.None));
        Assert.Equal("privacy.request_already_pending", ex.Message);
    }

    [Fact]
    public async Task GetMyPrivacyRequests_ReturnsOnlyTheCallingActorsRequests()
    {
        var repository = new FakePrivacyRequestRepository();
        var actorId = PlatformActorId.New();
        var otherActorId = PlatformActorId.New();
        await new RequestDataExportHandler(repository).HandleAsync(new RequestDataExportCommand(actorId), CancellationToken.None);
        await new RequestDataExportHandler(repository).HandleAsync(new RequestDataExportCommand(otherActorId), CancellationToken.None);

        var result = await new GetMyPrivacyRequestsQueryHandler(repository).HandleAsync(new GetMyPrivacyRequestsQuery(actorId), CancellationToken.None);

        var dto = Assert.Single(result);
        Assert.Equal("DataExport", dto.RequestType);
    }

    // ── #3860 — the operator queue and the human resolution it records ──────────────────────────

    [Fact]
    public async Task Resolve_Completed_MovesAnExportToItsTerminalState()
    {
        var repository = new FakePrivacyRequestRepository();
        var actorId = PlatformActorId.New();
        await new RequestDataExportHandler(repository).HandleAsync(new RequestDataExportCommand(actorId), CancellationToken.None);
        var request = Assert.Single(await repository.GetAllByActorAsync(actorId, CancellationToken.None));

        await new ResolvePrivacyRequestHandler(repository, new OperatorAuditTrail(new RecordingOperatorAuditRepository())).HandleAsync(
            new ResolvePrivacyRequestCommand(request.Id, Completed: true, "danylo@example.com", "sent", ArtifactReference: "archive-key", Operator: null),
            CancellationToken.None);

        Assert.Equal(PrivacyRequestStatus.Completed, request.Status);
        Assert.Equal("danylo@example.com", request.ResolvedBy);
    }

    // DEC-303 (#7556): a deletion is not closed by a note — only by executing it after every step.
    [Fact]
    public async Task Resolve_Completed_OnADeletion_IsRefused_AndLeavesItOpen()
    {
        var repository = new FakePrivacyRequestRepository();
        var actorId = PlatformActorId.New();
        await new RequestAccountDeletionHandler(repository).HandleAsync(new RequestAccountDeletionCommand(actorId), CancellationToken.None);
        var request = Assert.Single(await repository.GetAllByActorAsync(actorId, CancellationToken.None));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ResolvePrivacyRequestHandler(repository, new OperatorAuditTrail(new RecordingOperatorAuditRepository())).HandleAsync(
                new ResolvePrivacyRequestCommand(request.Id, Completed: true, "danylo@example.com", "erased", ArtifactReference: null, Operator: null),
                CancellationToken.None));

        Assert.Equal("privacy.steps_incomplete", ex.Message);
        Assert.Equal(PrivacyRequestStatus.Requested, request.Status);
    }

    [Fact]
    public async Task Resolve_Rejected_WithoutAReason_IsRefusedByTheDomain()
    {
        var repository = new FakePrivacyRequestRepository();
        var actorId = PlatformActorId.New();
        await new RequestDataExportHandler(repository).HandleAsync(new RequestDataExportCommand(actorId), CancellationToken.None);
        var request = Assert.Single(await repository.GetAllByActorAsync(actorId, CancellationToken.None));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new ResolvePrivacyRequestHandler(repository, new OperatorAuditTrail(new RecordingOperatorAuditRepository())).HandleAsync(
                new ResolvePrivacyRequestCommand(request.Id, Completed: false, "danylo@example.com", null, ArtifactReference: null, Operator: null),
                CancellationToken.None));

        Assert.Equal("privacy.rejection_reason_required", ex.Message);
        Assert.Equal(PrivacyRequestStatus.Requested, request.Status);
    }

    [Fact]
    public async Task Resolve_UnknownRequest_Throws()
    {
        var repository = new FakePrivacyRequestRepository();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new ResolvePrivacyRequestHandler(repository, new OperatorAuditTrail(new RecordingOperatorAuditRepository())).HandleAsync(
                new ResolvePrivacyRequestCommand(PrivacyRequestId.New(), Completed: true, "danylo@example.com", null, ArtifactReference: null, Operator: null),
                CancellationToken.None));

        Assert.Equal("privacy.request_not_found", ex.Message);
    }

    // The queue is driven by a deadline, so the request closest to breaching it comes first.
    [Fact]
    public async Task Queue_OrdersPendingOldestFirst()
    {
        var now = DateTimeOffset.UtcNow;
        var repository = new FakePrivacyRequestRepository();
        var newest = PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.DataExport, now.AddDays(-1));
        var oldest = PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.AccountDeletion, now.AddDays(-40));
        await repository.AddAsync(newest, CancellationToken.None);
        await repository.AddAsync(oldest, CancellationToken.None);

        var queue = await new GetPrivacyRequestQueueQueryHandler(repository)
            .HandleAsync(new GetPrivacyRequestQueueQuery(now), CancellationToken.None);

        Assert.Equal(oldest.Id.Value, queue[0].Id);
        Assert.Equal(newest.Id.Value, queue[1].Id);
    }

    [Fact]
    public async Task Queue_KeepsRecentlyResolvedAndDropsOlderOnes()
    {
        var now = DateTimeOffset.UtcNow;
        var repository = new FakePrivacyRequestRepository();

        var recent = PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.AccountDeletion, now.AddDays(-40));
        recent.CompleteForTest("danylo@example.com", null, now.AddDays(-3));

        var stale = PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.AccountDeletion, now.AddDays(-200));
        stale.CompleteForTest("danylo@example.com", null, now.AddDays(-90));

        await repository.AddAsync(recent, CancellationToken.None);
        await repository.AddAsync(stale, CancellationToken.None);

        var queue = await new GetPrivacyRequestQueueQueryHandler(repository)
            .HandleAsync(new GetPrivacyRequestQueueQuery(now), CancellationToken.None);

        // The control the assertion needs: `recent` proves the query returns resolved rows at all, so
        // `stale`'s absence is the window doing its job and not an empty result for some other reason.
        var kept = Assert.Single(queue);
        Assert.Equal(recent.Id.Value, kept.Id);
    }

    [Fact]
    public async Task Queue_PutsEveryPendingRequestAheadOfEveryResolvedOne()
    {
        var now = DateTimeOffset.UtcNow;
        var repository = new FakePrivacyRequestRepository();

        // Resolved yesterday but requested long before the pending one — recency must not float it up.
        var resolved = PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.AccountDeletion, now.AddDays(-60));
        resolved.CompleteForTest("danylo@example.com", null, now.AddDays(-1));
        var pending = PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.AccountDeletion, now.AddHours(-2));

        await repository.AddAsync(resolved, CancellationToken.None);
        await repository.AddAsync(pending, CancellationToken.None);

        var queue = await new GetPrivacyRequestQueueQueryHandler(repository)
            .HandleAsync(new GetPrivacyRequestQueueQuery(now), CancellationToken.None);

        Assert.Equal(pending.Id.Value, queue[0].Id);
        Assert.Equal(resolved.Id.Value, queue[1].Id);
    }
}
