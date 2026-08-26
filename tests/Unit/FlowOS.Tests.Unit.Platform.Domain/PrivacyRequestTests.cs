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

    [Fact]
    public void Complete_RecordsResolverAndRaisesCompleted()
    {
        var request = PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.AccountDeletion, DateTimeOffset.UtcNow);
        request.ClearDomainEvents();
        var resolvedAt = DateTimeOffset.UtcNow;

        request.Complete("danylo@example.com", "erased from CRM and Booking", resolvedAt);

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

        request.Complete("danylo@example.com", null, DateTimeOffset.UtcNow);

        Assert.Equal(PrivacyRequestStatus.Completed, request.Status);
        Assert.Null(request.ResolutionNote);
    }

    [Fact]
    public void Complete_TreatsWhitespaceNoteAsNone()
    {
        var request = Requested();

        request.Complete("danylo@example.com", "   ", DateTimeOffset.UtcNow);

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
            () => request.Complete(resolver, null, DateTimeOffset.UtcNow));

        Assert.Equal("privacy.resolver_required", ex.Message);
        Assert.Equal(PrivacyRequestStatus.Requested, request.Status);
    }

    [Fact]
    public void Complete_RefusesASecondResolution()
    {
        var request = Requested();
        var first = DateTimeOffset.UtcNow.AddDays(-1);
        request.Complete("danylo@example.com", "done", first);

        var ex = Assert.Throws<InvalidOperationException>(
            () => request.Complete("someone.else@example.com", "again", DateTimeOffset.UtcNow));

        Assert.Equal("privacy.request_already_resolved", ex.Message);
        // The point of refusing: the record of WHO discharged the obligation, and when, survives intact.
        Assert.Equal("danylo@example.com", request.ResolvedBy);
        Assert.Equal(first, request.ResolvedAtUtc);
    }

    [Fact]
    public void Reject_RefusesAfterCompletion()
    {
        var request = Requested();
        request.Complete("danylo@example.com", null, DateTimeOffset.UtcNow);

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
            () => request.Complete("danylo@example.com", null, DateTimeOffset.UtcNow));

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
            () => request.Complete("danylo@example.com", null, DateTimeOffset.UtcNow, artifactReference));

        Assert.Equal("privacy.export_artifact_required", ex.Message);
    }

    [Fact]
    public void Complete_DataExport_RecordsTheArtifactReference()
    {
        var request = PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.DataExport, DateTimeOffset.UtcNow);

        request.Complete("danylo@example.com", "sent", DateTimeOffset.UtcNow, "https://export.example.com/abc123");

        Assert.Equal(PrivacyRequestStatus.Completed, request.Status);
        Assert.Equal("https://export.example.com/abc123", request.ArtifactReference);
    }

    [Fact]
    public void Complete_AccountDeletion_LeavesTheArtifactReferenceNull()
    {
        var request = PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.AccountDeletion, DateTimeOffset.UtcNow);

        request.Complete("danylo@example.com", "erased", DateTimeOffset.UtcNow);

        Assert.Null(request.ArtifactReference);
    }

    [Fact]
    public void ClearDomainEvents_EmptiesTheCollection()
    {
        var request = PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.DataExport, DateTimeOffset.UtcNow);

        request.ClearDomainEvents();

        Assert.Empty(request.DomainEvents);
    }
}
