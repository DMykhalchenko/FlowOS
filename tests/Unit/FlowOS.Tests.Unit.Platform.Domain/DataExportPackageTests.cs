using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Privacy;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

public class DataExportPackageTests
{
    private const string Token = "export-token-for-tests-only";
    private const string ArtifactRef = "privacy-exports/9f2c/package.zip";

    private static DataExportPackage Building(DateTimeOffset now) =>
        DataExportPackage.Begin(PlatformActorId.New(), PrivacyRequestId.New(), now);

    private static DataExportPackage Built(DateTimeOffset now)
    {
        var package = Building(now);
        package.Build(ArtifactRef, DataExportDeliveryLink.Issue(Token, now), now);
        package.ClearDomainEvents();
        return package;
    }

    // #12191 — the person takes the file in the app, signed in; a fixed anchor, every other instant an offset from it.
    private static readonly DateTimeOffset At = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TakeInApp_ByTheActor_RecordsTheDelivery_Once()
    {
        var package = Built(At);

        package.TakeInApp(package.ActorId, At.AddHours(1));
        package.TakeInApp(package.ActorId, At.AddHours(2));

        Assert.Equal(DataExportPackageStatus.Delivered, package.Status);
        Assert.Equal(At.AddHours(1), package.DeliveredAtUtc);
        Assert.Single(package.DomainEvents.OfType<DataExportPackageDelivered>());
    }

    [Fact]
    public void TakeInApp_SpendsNoUseOfTheLink()
    {
        var package = Built(At);

        package.TakeInApp(package.ActorId, At.AddHours(1));

        Assert.Equal(0, package.DeliveryLink!.Value.UseCount);
    }

    [Fact]
    public void TakeInApp_BySomebodyElse_IsRefusedLikeAWrongToken()
    {
        var package = Built(At);

        var refused = Assert.Throws<InvalidOperationException>(() => package.TakeInApp(PlatformActorId.New(), At.AddHours(1)));

        Assert.Equal("privacy.export_link_invalid", refused.Message);
        Assert.Equal(DataExportPackageStatus.Built, package.Status);
    }

    [Fact]
    public void TakeInApp_AfterTheLinkWindow_IsRefused()
    {
        var package = Built(At);

        var refused = Assert.Throws<InvalidOperationException>(
            () => package.TakeInApp(package.ActorId, At + DataExportDeliveryLink.Lifetime + TimeSpan.FromMinutes(1)));

        Assert.Equal("privacy.export_link_invalid", refused.Message);
    }

    [Fact]
    public void TakeInApp_WhileStillBuilding_IsRefused()
    {
        var package = Building(At);

        Assert.Throws<InvalidOperationException>(() => package.TakeInApp(package.ActorId, At.AddHours(1)));
    }

    [Fact]
    public void TakeInApp_OfAFailedPackageWhoseArchiveStands_DeliversIt()
    {
        var package = Built(At);
        package.Fail("privacy.export_notification_undeliverable", At.AddMinutes(5));

        package.TakeInApp(package.ActorId, At.AddHours(1));

        Assert.Equal(DataExportPackageStatus.Delivered, package.Status);
    }

    [Fact]
    public void Begin_StartsBuildingAndRaisesNothing()
    {
        var actorId = PlatformActorId.New();
        var requestId = PrivacyRequestId.New();
        var now = DateTimeOffset.UtcNow;

        var package = DataExportPackage.Begin(actorId, requestId, now);

        Assert.Equal(actorId, package.ActorId);
        Assert.Equal(requestId, package.PrivacyRequestId);
        Assert.Equal(DataExportPackageStatus.Building, package.Status);
        Assert.Equal(now, package.RequestedAtUtc);
        Assert.Null(package.ArtifactRef);
        Assert.Null(package.DeliveryLink);
        Assert.Empty(package.DomainEvents);
    }

    [Fact]
    public void Build_RecordsTheArtifactAndRaisesBuilt()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Building(now);
        var builtAt = now.AddMinutes(2);

        package.Build(ArtifactRef, DataExportDeliveryLink.Issue(Token, builtAt), builtAt);

        Assert.Equal(DataExportPackageStatus.Built, package.Status);
        Assert.Equal(ArtifactRef, package.ArtifactRef);
        Assert.Equal(builtAt, package.BuiltAtUtc);
        var evt = Assert.IsType<DataExportPackageBuilt>(Assert.Single(package.DomainEvents));
        Assert.Equal(package.Id, evt.PackageId);
        Assert.Equal(package.PrivacyRequestId, evt.RequestId);
        Assert.Equal(ArtifactRef, evt.ArtifactReference);
    }

    [Fact]
    public void Build_RefusesASecondTimeSoNoStoredArchiveIsOrphaned()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Built(now);

        var error = Assert.Throws<InvalidOperationException>(
            () => package.Build("privacy-exports/other/package.zip", DataExportDeliveryLink.Issue(Token, now), now));

        Assert.Equal("privacy.export_package_not_building", error.Message);
        Assert.Equal(ArtifactRef, package.ArtifactRef);
    }

    [Fact]
    public void RecordDelivered_BeforeBuilt_IsRefused()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Building(now);

        var error = Assert.Throws<InvalidOperationException>(() => package.RecordDelivered(now));

        Assert.Equal("privacy.export_package_not_built", error.Message);
        Assert.Equal(DataExportPackageStatus.Building, package.Status);
        Assert.Empty(package.DomainEvents);
    }

    [Fact]
    public void RecordDelivered_RaisesDeliveredCarryingTheArtifactReference()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Built(now);
        var deliveredAt = now.AddMinutes(1);

        package.RecordDelivered(deliveredAt);

        Assert.Equal(DataExportPackageStatus.Delivered, package.Status);
        Assert.Equal(deliveredAt, package.DeliveredAtUtc);
        var evt = Assert.IsType<DataExportPackageDelivered>(Assert.Single(package.DomainEvents));
        Assert.Equal(ArtifactRef, evt.ArtifactReference);
        Assert.Equal(package.PrivacyRequestId, evt.RequestId);
    }

    [Fact]
    public void RecordDelivered_IsIdempotentOnRedelivery()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Built(now);
        package.RecordDelivered(now);
        var firstDeliveredAt = package.DeliveredAtUtc;
        package.ClearDomainEvents();

        package.RecordDelivered(now.AddHours(1));

        Assert.Equal(firstDeliveredAt, package.DeliveredAtUtc);
        Assert.Empty(package.DomainEvents);
    }

    [Fact]
    public void ConsumeLink_CountsTheUseAndRaisesTheAuditEvent()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Built(now);
        var openedAt = now.AddHours(6);

        package.ConsumeLink(Token, openedAt);

        Assert.Equal(1, package.DeliveryLink!.Value.UseCount);
        var evt = Assert.IsType<DataExportLinkConsumed>(Assert.Single(package.DomainEvents));
        Assert.Equal(1, evt.UseCount);
        Assert.Equal(openedAt, evt.ConsumedAtUtc);
    }

    [Fact]
    public void ConsumeLink_StillWorksAfterDelivery()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Built(now);
        package.RecordDelivered(now);
        package.ClearDomainEvents();

        package.ConsumeLink(Token, now.AddDays(1));

        Assert.Equal(1, package.DeliveryLink!.Value.UseCount);
    }

    [Fact]
    public void ConsumeLink_WithTheWrongToken_IsRefused()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Built(now);

        var error = Assert.Throws<InvalidOperationException>(() => package.ConsumeLink("export-token-for-tests-onlY", now));

        Assert.Equal("privacy.export_link_invalid", error.Message);
        Assert.Equal(0, package.DeliveryLink!.Value.UseCount);
    }

    [Fact]
    public void ConsumeLink_BeforeAnyLinkExists_IsRefusedAsInvalidNotAsMissing()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Building(now);

        var error = Assert.Throws<InvalidOperationException>(() => package.ConsumeLink(Token, now));

        Assert.Equal("privacy.export_link_invalid", error.Message);
    }

    [Fact]
    public void ConsumeLink_OnAFailedPackage_IsRefused()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Built(now);
        package.Fail("payments export query timed out", now);

        var error = Assert.Throws<InvalidOperationException>(() => package.ConsumeLink(Token, now));

        Assert.Equal("privacy.export_link_invalid", error.Message);
    }

    [Fact]
    public void ConsumeLink_OnceExpired_IsRefused()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Built(now);

        var error = Assert.Throws<InvalidOperationException>(
            () => package.ConsumeLink(Token, now.Add(DataExportDeliveryLink.Lifetime).AddTicks(1)));

        Assert.Equal("privacy.export_link_expired", error.Message);
    }

    [Fact]
    public void ConsumeLink_OnceTheUseBudgetIsSpent_IsRefused()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Built(now);

        for (var i = 0; i < DataExportDeliveryLink.UseBudget; i++)
            package.ConsumeLink(Token, now);

        var error = Assert.Throws<InvalidOperationException>(() => package.ConsumeLink(Token, now));

        Assert.Equal("privacy.export_link_exhausted", error.Message);
        Assert.Equal(DataExportDeliveryLink.UseBudget, package.DeliveryLink!.Value.UseCount);
    }

    [Fact]
    public void Fail_FromBuilding_RecordsTheReasonAndNamesItInTheEvent()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Building(now);

        package.Fail("booking export query timed out", now);

        Assert.Equal(DataExportPackageStatus.Failed, package.Status);
        Assert.Equal("booking export query timed out", package.FailureReason);
        var evt = Assert.IsType<DataExportPackageFailed>(Assert.Single(package.DomainEvents));
        Assert.Equal("booking export query timed out", evt.Reason);
        Assert.Equal(package.PrivacyRequestId, evt.RequestId);
    }

    [Fact]
    public void Fail_FromBuilt_IsAllowedBecauseTheNotificationCanBeRejected()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Built(now);

        package.Fail("notification transport rejected the message", now);

        Assert.Equal(DataExportPackageStatus.Failed, package.Status);
        Assert.Null(package.DeliveredAtUtc);
        Assert.IsType<DataExportPackageFailed>(Assert.Single(package.DomainEvents));
    }

    [Fact]
    public void Fail_AfterDelivery_ChangesNothingAndDoesNotThrow()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Built(now);
        package.RecordDelivered(now);
        package.ClearDomainEvents();

        package.Fail("second send was rejected after the first had already gone out", now);

        Assert.Equal(DataExportPackageStatus.Delivered, package.Status);
        Assert.Null(package.FailureReason);
        Assert.Empty(package.DomainEvents);
    }

    [Fact]
    public void RecordDelivered_AfterAFailedSend_StillDeliversOnceTheRetrySucceeds()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Built(now);
        package.Fail("notification transport rejected the message", now);
        package.ClearDomainEvents();

        package.RecordDelivered(now.AddMinutes(10));

        Assert.Equal(DataExportPackageStatus.Delivered, package.Status);
        Assert.Equal("notification transport rejected the message", package.FailureReason);
        Assert.IsType<DataExportPackageDelivered>(Assert.Single(package.DomainEvents));
    }

    [Fact]
    public void RecordDelivered_OnAPackageThatNeverBuilt_IsStillRefused()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Building(now);
        package.Fail("crm export query timed out", now);

        var error = Assert.Throws<InvalidOperationException>(() => package.RecordDelivered(now));

        Assert.Equal("privacy.export_package_not_built", error.Message);
        Assert.Equal(DataExportPackageStatus.Failed, package.Status);
    }

    [Fact]
    public void Build_WithALinkThatNeverPassedThroughIssue_IsRefused()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Building(now);

        var error = Assert.Throws<InvalidOperationException>(
            () => package.Build(ArtifactRef, default, now));

        Assert.Equal("privacy.export_link_unusable", error.Message);
        Assert.Equal(DataExportPackageStatus.Building, package.Status);
        Assert.Null(package.ArtifactRef);
    }

    [Fact]
    public void Build_WithAnAlreadyExpiredLink_IsRefused()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Building(now);
        var stale = DataExportDeliveryLink.Issue(Token, now.AddDays(-8));

        var error = Assert.Throws<InvalidOperationException>(() => package.Build(ArtifactRef, stale, now));

        Assert.Equal("privacy.export_link_unusable", error.Message);
    }

    [Fact]
    public void Build_WithoutAnArtifactReference_IsRefusedWithADomainKey()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Building(now);

        var error = Assert.Throws<InvalidOperationException>(
            () => package.Build("  ", DataExportDeliveryLink.Issue(Token, now), now));

        Assert.Equal("privacy.export_artifact_ref_required", error.Message);
    }

    [Fact]
    public void Fail_IsIdempotentAndKeepsTheFirstReason()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Building(now);
        package.Fail("crm export query timed out", now);
        package.ClearDomainEvents();

        package.Fail("something else", now.AddMinutes(5));

        Assert.Equal("crm export query timed out", package.FailureReason);
        Assert.Empty(package.DomainEvents);
    }

    [Fact]
    public void Fail_WithoutAReason_IsRefused()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Building(now);

        var error = Assert.Throws<InvalidOperationException>(() => package.Fail("   ", now));

        Assert.Equal("privacy.export_failure_reason_required", error.Message);
        Assert.Equal(DataExportPackageStatus.Building, package.Status);
    }

    [Fact]
    public void Collect_OnAPackageWithALiveLink_IsRefused()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Built(now);

        var error = Assert.Throws<InvalidOperationException>(
            () => package.Collect(now.Add(DataExportDeliveryLink.Lifetime).AddDays(-1)));

        Assert.Equal("privacy.export_package_link_not_expired", error.Message);
        Assert.Equal(ArtifactRef, package.ArtifactRef);
        Assert.Empty(package.DomainEvents);
    }

    [Fact]
    public void Collect_OnceTheLinkHasExpired_ClearsTheArtifactRefAndKeepsTheAuditTrail()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Built(now);
        package.RecordDelivered(now);
        package.ClearDomainEvents();

        var collectedAt = now.Add(DataExportDeliveryLink.Lifetime).AddTicks(1);
        package.Collect(collectedAt);

        Assert.Null(package.ArtifactRef);
        // The row survives as the audit trail — status and the built/delivered stamps stay readable.
        Assert.Equal(DataExportPackageStatus.Delivered, package.Status);
        Assert.Equal(now, package.BuiltAtUtc);
        Assert.Equal(now, package.DeliveredAtUtc);
        var evt = Assert.IsType<DataExportPackageCollected>(Assert.Single(package.DomainEvents));
        Assert.Equal(ArtifactRef, evt.CollectedArtifactReference);
        Assert.Equal(package.PrivacyRequestId, evt.RequestId);
        Assert.Equal(collectedAt, evt.CollectedAtUtc);
    }

    [Fact]
    public void Collect_IsIdempotentOnceAlreadyCollected()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Built(now);
        var expiredAt = now.Add(DataExportDeliveryLink.Lifetime).AddTicks(1);
        package.Collect(expiredAt);
        package.ClearDomainEvents();

        package.Collect(expiredAt.AddDays(1));

        Assert.Null(package.ArtifactRef);
        Assert.Empty(package.DomainEvents);
    }

    [Fact]
    public void Collect_OnAPackageThatNeverBuilt_IsANoOp()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Building(now);

        package.Collect(now);

        Assert.Null(package.ArtifactRef);
        Assert.Empty(package.DomainEvents);
    }

    [Fact]
    public void Erase_BypassesTheExpiryGuardBecauseTheActorIsBeingDeletedAnyway()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Built(now);

        // The link is nowhere near expired — Erase must still collect it, unlike Collect.
        package.Erase(now.AddMinutes(5));

        Assert.Null(package.ArtifactRef);
        var evt = Assert.IsType<DataExportPackageCollected>(Assert.Single(package.DomainEvents));
        Assert.Equal(ArtifactRef, evt.CollectedArtifactReference);
    }

    [Fact]
    public void Erase_IsIdempotentAndDoesNotThrowWithNothingToCollect()
    {
        var now = DateTimeOffset.UtcNow;
        var package = Building(now);

        package.Erase(now);

        Assert.Null(package.ArtifactRef);
        Assert.Empty(package.DomainEvents);
    }
}
