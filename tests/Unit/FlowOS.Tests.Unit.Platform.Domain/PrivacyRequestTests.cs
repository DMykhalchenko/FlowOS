using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Privacy;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

public class PrivacyRequestTests
{
    [Fact]
    public void Request_DataExport_SetsStateAndRaisesDataExportRequested()
    {
        var actorId = PlatformActorId.New();
        var now = DateTimeOffset.UtcNow;

        var request = PrivacyRequest.Request(actorId, PrivacyRequestType.DataExport, now);

        Assert.Equal(actorId, request.ActorId);
        Assert.Equal(PrivacyRequestType.DataExport, request.RequestType);
        Assert.Equal(PrivacyRequestStatus.Requested, request.Status);
        Assert.Equal(now, request.RequestedAtUtc);
        var raised = Assert.Single(request.DomainEvents);
        var evt = Assert.IsType<DataExportRequested>(raised);
        Assert.Equal(actorId, evt.ActorId);
        Assert.Equal(request.Id, evt.RequestId);
    }

    [Fact]
    public void Request_AccountDeletion_RaisesAccountDeletionRequested()
    {
        var actorId = PlatformActorId.New();
        var now = DateTimeOffset.UtcNow;

        var request = PrivacyRequest.Request(actorId, PrivacyRequestType.AccountDeletion, now);

        Assert.Equal(PrivacyRequestType.AccountDeletion, request.RequestType);
        var raised = Assert.Single(request.DomainEvents);
        var evt = Assert.IsType<AccountDeletionRequested>(raised);
        Assert.Equal(actorId, evt.ActorId);
        Assert.Equal(request.Id, evt.RequestId);
    }

    // #10541 (DEC-303 item 1) — «виправлення» is the third type; its ordinal is appended after the two persisted ones.
    [Fact]
    public void Request_DataCorrection_RaisesDataCorrectionRequested_AndIsTheThirdType()
    {
        var actorId = PlatformActorId.New();

        var request = PrivacyRequest.Request(actorId, PrivacyRequestType.DataCorrection, new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero));

        Assert.Equal(2, (int)PrivacyRequestType.DataCorrection);
        Assert.Equal(PrivacyRequestStatus.Requested, request.Status);
        var evt = Assert.IsType<DataCorrectionRequested>(Assert.Single(request.DomainEvents));
        Assert.Equal(actorId, evt.ActorId);
        Assert.Equal(request.Id, evt.RequestId);
    }

    [Fact]
    public void DataCorrection_IsCompletedWithANote_NeedingNeitherAnArtifactNorSteps_AndRefusedWithAReason()
    {
        var at = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var completed = PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.DataCorrection, at);
        var refused = PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.DataCorrection, at);

        completed.Complete("operator@example.com", "name corrected in the history", at.AddDays(2));
        refused.Reject("operator@example.com", "could not verify the requester", at.AddDays(2));

        Assert.Equal(PrivacyRequestStatus.Completed, completed.Status);
        Assert.Equal("name corrected in the history", completed.ResolutionNote);
        Assert.Contains(completed.DomainEvents, e => e is PrivacyRequestCompleted c && c.RequestType == PrivacyRequestType.DataCorrection);
        Assert.Equal(PrivacyRequestStatus.Rejected, refused.Status);
        Assert.Contains(refused.DomainEvents, e => e is PrivacyRequestRejected r && r.RequestType == PrivacyRequestType.DataCorrection);
    }

    [Fact]
    public void Complete_RecordsResolverAndRaisesCompleted()
    {
        var request = PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.AccountDeletion, DateTimeOffset.UtcNow);
        request.ClearDomainEvents();
        var resolvedAt = DateTimeOffset.UtcNow;

        request.CompleteForTest("danylo@example.com", "erased from CRM and Booking", resolvedAt);

        Assert.Equal(PrivacyRequestStatus.Completed, request.Status);
        Assert.Equal("danylo@example.com", request.ResolvedBy);
        Assert.Equal("erased from CRM and Booking", request.ResolutionNote);
        Assert.Equal(resolvedAt, request.ResolvedAtUtc);

        var evt = Assert.IsType<PrivacyRequestCompleted>(Assert.Single(request.DomainEvents));
        Assert.Equal(request.Id, evt.RequestId);
        Assert.Equal(PrivacyRequestType.AccountDeletion, evt.RequestType);
        Assert.Equal("danylo@example.com", evt.ResolvedBy);
    }

    [Fact]
    public void Complete_AcceptsNoNote()
    {
        var request = Requested();

        request.CompleteForTest("danylo@example.com", null, DateTimeOffset.UtcNow);

        Assert.Equal(PrivacyRequestStatus.Completed, request.Status);
        Assert.Null(request.ResolutionNote);
    }

    [Fact]
    public void Complete_TreatsWhitespaceNoteAsNone()
    {
        var request = Requested();

        request.CompleteForTest("danylo@example.com", "   ", DateTimeOffset.UtcNow);

        Assert.Null(request.ResolutionNote);
    }

    [Fact]
    public void Reject_RecordsReasonAndRaisesRejected()
    {
        var request = Requested();
        request.ClearDomainEvents();

        request.Reject("danylo@example.com", "could not verify the requester", DateTimeOffset.UtcNow);

        Assert.Equal(PrivacyRequestStatus.Rejected, request.Status);
        Assert.Equal("could not verify the requester", request.ResolutionNote);

        var evt = Assert.IsType<PrivacyRequestRejected>(Assert.Single(request.DomainEvents));
        Assert.Equal("could not verify the requester", evt.Reason);
    }

    // The asymmetry with Complete is the point: a refusal the person cannot be told the grounds for is
    // indistinguishable from silently dropping the request.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Reject_RefusesWithoutAReason(string? reason)
    {
        var request = Requested();

        var ex = Assert.Throws<InvalidOperationException>(
            () => request.Reject("danylo@example.com", reason!, DateTimeOffset.UtcNow));

        Assert.Equal("privacy.rejection_reason_required", ex.Message);
        Assert.Equal(PrivacyRequestStatus.Requested, request.Status);
        Assert.Null(request.ResolvedAtUtc);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Resolve_RefusesWithoutAResolver(string resolver)
    {
        var request = Requested();

        var ex = Assert.Throws<InvalidOperationException>(
            () => request.CompleteForTest(resolver, null, DateTimeOffset.UtcNow));

        Assert.Equal("privacy.resolver_required", ex.Message);
        Assert.Equal(PrivacyRequestStatus.Requested, request.Status);
    }

    [Fact]
    public void Complete_RefusesASecondResolution()
    {
        var request = Requested();
        var first = DateTimeOffset.UtcNow.AddDays(-1);
        request.CompleteForTest("danylo@example.com", "done", first);

        var ex = Assert.Throws<InvalidOperationException>(
            () => request.CompleteForTest("someone.else@example.com", "again", DateTimeOffset.UtcNow));

        Assert.Equal("privacy.request_already_resolved", ex.Message);
        // The point of refusing: the record of WHO discharged the obligation, and when, survives intact.
        Assert.Equal("danylo@example.com", request.ResolvedBy);
        Assert.Equal(first, request.ResolvedAtUtc);
    }

    [Fact]
    public void Reject_RefusesAfterCompletion()
    {
        var request = Requested();
        request.CompleteForTest("danylo@example.com", null, DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(
            () => request.Reject("danylo@example.com", "changed my mind", DateTimeOffset.UtcNow));

        Assert.Equal("privacy.request_already_resolved", ex.Message);
        Assert.Equal(PrivacyRequestStatus.Completed, request.Status);
    }

    // AccountDeletion — not DataExport — because these scaffolding tests exercise the generic
    // resolve/reject state machine and must not incidentally depend on DataExport's artifact
    // requirement below.
    private static PrivacyRequest Requested() =>
        PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.AccountDeletion, DateTimeOffset.UtcNow);

    // ── #4533 — a completed DataExport must carry where the export landed ──────────────────────

    [Fact]
    public void Complete_DataExport_RefusesWithoutAnArtifactReference()
    {
        var request = PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.DataExport, DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(
            () => request.CompleteForTest("danylo@example.com", null, DateTimeOffset.UtcNow));

        Assert.Equal("privacy.export_artifact_required", ex.Message);
        Assert.Equal(PrivacyRequestStatus.Requested, request.Status);
        Assert.Null(request.ArtifactReference);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Complete_DataExport_RefusesAWhitespaceArtifactReference(string artifactReference)
    {
        var request = PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.DataExport, DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(
            () => request.CompleteForTest("danylo@example.com", null, DateTimeOffset.UtcNow, artifactReference));

        Assert.Equal("privacy.export_artifact_required", ex.Message);
    }

    [Fact]
    public void Complete_DataExport_RecordsTheArtifactReference()
    {
        var request = PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.DataExport, DateTimeOffset.UtcNow);

        request.CompleteForTest("danylo@example.com", "sent", DateTimeOffset.UtcNow, "https://export.example.com/abc123");

        Assert.Equal(PrivacyRequestStatus.Completed, request.Status);
        Assert.Equal("https://export.example.com/abc123", request.ArtifactReference);
    }

    [Fact]
    public void Complete_AccountDeletion_LeavesTheArtifactReferenceNull()
    {
        var request = PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.AccountDeletion, DateTimeOffset.UtcNow);

        request.CompleteForTest("danylo@example.com", "erased", DateTimeOffset.UtcNow);

        Assert.Null(request.ArtifactReference);
    }

    [Fact]
    public void ClearDomainEvents_EmptiesTheCollection()
    {
        var request = PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.DataExport, DateTimeOffset.UtcNow);

        request.ClearDomainEvents();

        Assert.Empty(request.DomainEvents);
    }

    // DEC-303 (#7556): the deletion is irreversible and opens only after every step.
    private static PrivacyRequest Deletion() =>
        PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.AccountDeletion, TimeProvider.System.GetUtcNow());

    private static readonly DateTimeOffset At = new(2026, 11, 16, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ExecuteDeletion_BeforeEveryStep_IsRefused_AndLeavesTheRequestOpen()
    {
        var request = Deletion();
        request.ConfirmIdentity("op@x.test", At);
        request.RecordFound("op@x.test", At);

        var ex = Assert.Throws<InvalidOperationException>(() => request.ExecuteDeletion("op@x.test", null, At));

        Assert.Equal("privacy.steps_incomplete", ex.Message);
        Assert.Equal(PrivacyRequestStatus.Requested, request.Status);
        Assert.DoesNotContain(request.Steps, s => s.Kind == PrivacyRequestStepKind.Executed);
    }

    [Fact]
    public void ExecuteDeletion_WhileTheSpacesAreHalfNotified_IsRefused()
    {
        var request = Deletion();
        request.ConfirmIdentity("op@x.test", At);
        request.RecordFound("op@x.test", At);
        request.RecordSpacesNotified("op@x.test", 2, 5, At);

        Assert.Equal("privacy.steps_incomplete",
            Assert.Throws<InvalidOperationException>(() => request.ExecuteDeletion("op@x.test", null, At)).Message);
    }

    [Theory]
    [InlineData(5, 5)]
    [InlineData(0, 0)]
    public void ExecuteDeletion_AfterEveryStep_CompletesAndRecordsTheExecutor(int notified, int total)
    {
        var request = Deletion();
        request.ConfirmIdentity("a@x.test", At);
        request.RecordFound("b@x.test", At.AddMinutes(1));
        request.RecordSpacesNotified("c@x.test", notified, total, At.AddMinutes(2));

        request.ExecuteDeletion("d@x.test", "erased", At.AddMinutes(3));

        Assert.Equal(PrivacyRequestStatus.Completed, request.Status);
        Assert.Equal(
            [PrivacyRequestStepKind.Confirmed, PrivacyRequestStepKind.Found, PrivacyRequestStepKind.SpacesNotified, PrivacyRequestStepKind.Executed],
            request.Steps.Select(s => s.Kind));
        Assert.Equal("d@x.test", request.Steps[^1].Actor);
    }

    [Fact]
    public void ASkippedStep_IsRefused()
    {
        var request = Deletion();

        Assert.Equal("privacy.steps_incomplete",
            Assert.Throws<InvalidOperationException>(() => request.RecordFound("op@x.test", At)).Message);
        request.ConfirmIdentity("op@x.test", At);
        Assert.Equal("privacy.steps_incomplete",
            Assert.Throws<InvalidOperationException>(() => request.RecordSpacesNotified("op@x.test", 1, 1, At)).Message);
    }

    [Fact]
    public void TheNotifiedCount_MovesForwardOnly_AndANoteIsNotNeededToRecordIt()
    {
        var request = Deletion();
        request.ConfirmIdentity("op@x.test", At);
        request.RecordFound("op@x.test", At);
        request.RecordSpacesNotified("op@x.test", 2, 5, At);
        request.RecordSpacesNotified("op@x.test", 4, 5, At.AddMinutes(1));

        Assert.Equal("privacy.step_count_regressed",
            Assert.Throws<InvalidOperationException>(() => request.RecordSpacesNotified("op@x.test", 1, 5, At)).Message);
        Assert.Equal(4, Assert.Single(request.Steps, s => s.Kind == PrivacyRequestStepKind.SpacesNotified).Done);
    }

    [Fact]
    public void StepsBelongToADeletion_NotToAnExport()
    {
        var export = PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.DataExport, At);

        Assert.Equal("privacy.steps_only_for_deletion",
            Assert.Throws<InvalidOperationException>(() => export.ConfirmIdentity("op@x.test", At)).Message);
    }

    [Fact]
    public void Complete_OnADeletion_WithoutExecuting_IsRefused()
    {
        var request = Deletion();

        Assert.Equal("privacy.steps_incomplete",
            Assert.Throws<InvalidOperationException>(() => request.Complete("op@x.test", "erased", At)).Message);
        Assert.Equal(PrivacyRequestStatus.Requested, request.Status);
    }

    // DEC-326 (#7594): the person withdraws a deletion request, only before the spaces are notified.
    [Fact]
    public void Cancel_BeforeTheSpacesAreNotified_MarksItCancelled_RaisesTheEvent_AndLeavesItUnresolved()
    {
        var request = Deletion();
        request.ConfirmIdentity("op@x.test", At);
        request.ClearDomainEvents();

        request.Cancel(At);

        Assert.Equal(PrivacyRequestStatus.Cancelled, request.Status);
        Assert.Null(request.ResolvedAtUtc);
        var evt = Assert.IsType<PrivacyRequestCancelled>(Assert.Single(request.DomainEvents));
        Assert.Equal(request.Id, evt.RequestId);
    }

    [Theory]
    [InlineData(0, 3)]
    [InlineData(2, 3)]
    [InlineData(3, 3)]
    [InlineData(0, 0)]
    public void Cancel_OnceTheSpacesStepHasStarted_IsRefused_AndLeavesItOpen(int notified, int total)
    {
        var request = Deletion();
        request.ConfirmIdentity("op@x.test", At);
        request.RecordFound("op@x.test", At);
        request.RecordSpacesNotified("op@x.test", notified, total, At);
        request.ClearDomainEvents();

        var ex = Assert.Throws<InvalidOperationException>(() => request.Cancel(At));

        Assert.Equal("privacy.cancel_after_spaces_notified", ex.Message);
        Assert.Equal(PrivacyRequestStatus.Requested, request.Status);
        Assert.Empty(request.DomainEvents);
    }

    [Fact]
    public void Cancel_OfAnExport_OrAResolvedRequest_IsRefused()
    {
        var export = PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.DataExport, At);
        Assert.Equal("privacy.cancel_only_deletion", Assert.Throws<InvalidOperationException>(() => export.Cancel(At)).Message);

        var cancelled = Deletion();
        cancelled.Cancel(At);
        Assert.Equal("privacy.request_already_resolved", Assert.Throws<InvalidOperationException>(() => cancelled.Cancel(At)).Message);
    }

    [Fact]
    public void ACancelledDeletion_CannotBeExecutedOrRefusedAfterwards()
    {
        var request = Deletion();
        request.ConfirmIdentity("op@x.test", At);
        request.RecordFound("op@x.test", At);
        request.Cancel(At);

        Assert.Throws<InvalidOperationException>(() => request.RecordSpacesNotified("op@x.test", 1, 1, At));
        Assert.Throws<InvalidOperationException>(() => request.ExecuteDeletion("op@x.test", null, At));
        Assert.Throws<InvalidOperationException>(() => request.Reject("op@x.test", "no", At));
    }
}
