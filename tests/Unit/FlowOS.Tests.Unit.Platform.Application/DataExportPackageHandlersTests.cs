using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

/// <summary>
/// #4617 — the five commands of the automated data-export path.
/// </summary>
/// <remarks>
/// What these tests are actually guarding is a division of labour: every refusal belongs to the
/// aggregate, and the handlers add no second opinion. So each refusal here is asserted by its dot-
/// namespaced key — a handler that re-implemented the rule would pass a "throws" assertion and fail
/// these, and a handler that decided something the aggregate did not would show up as a key nobody
/// else raises.
/// </remarks>
public sealed class DataExportPackageHandlersTests
{
    private static readonly PlatformActorId Actor = new(Guid.NewGuid());

    private readonly FakeDataExportPackageRepository _packages = new();
    private readonly RecordingPrivacyExportStore _store = new();

    private BuildDataExportPackageHandler Build() => new(_packages, _store);

    private static PrivacyRequestId ARequest() => new(Guid.NewGuid());

    [Fact]
    public async Task Build_RecordsTheArchiveAndMintsAUsableLink()
    {
        var request = ARequest();
        var reference = PrivacyExportArtifact.NewReference();

        var built = await Build().HandleAsync(new BuildDataExportPackageCommand(Actor, request, reference), default);

        Assert.NotNull(built);
        Assert.Equal(reference, built.ArtifactRef);
        Assert.False(string.IsNullOrWhiteSpace(built.Token));

        var package = Assert.Single(_packages.Stored);
        Assert.Equal(DataExportPackageStatus.Built, package.Status);
        Assert.True(package.DeliveryLink!.Value.IsUsable(DateTimeOffset.UtcNow));
    }

    // The link is the credential guarding a complete personal dossier, so two people's packages must not
    // be reachable with one another's token. Two builds, two tokens — a handler that minted a constant,
    // or reused one, passes every other test in this file.
    [Fact]
    public async Task Build_MintsADifferentTokenEachTime()
    {
        var first = await Build().HandleAsync(new BuildDataExportPackageCommand(Actor, ARequest(), "a1"), default);
        var second = await Build().HandleAsync(new BuildDataExportPackageCommand(Actor, ARequest(), "b2"), default);

        Assert.NotEqual(first!.Token, second!.Token);
    }

    // The outbox delivers DataExportRequested at least once, so this is an ordinary sequence and not an
    // edge case: assembly runs twice and the second run must not mint a second link.
    [Fact]
    public async Task Build_OnARedelivery_AnswersWithTheLiveLinkAndCollectsTheRedundantArchive()
    {
        var request = ARequest();
        var first = await Build().HandleAsync(new BuildDataExportPackageCommand(Actor, request, "first-archive"), default);

        var second = await Build().HandleAsync(new BuildDataExportPackageCommand(Actor, request, "second-archive"), default);

        Assert.Equal(first!.Token, second!.Token);
        Assert.Equal("first-archive", second.ArtifactRef);
        Assert.Single(_packages.Stored);
        // The dossier the second assembly stored is now unreachable and nothing else would collect it.
        Assert.Equal(["second-archive"], _store.Deleted);
    }

    // The same redelivery, with the assembler having written its bytes under the same key. Deleting the
    // "redundant" archive here would destroy the one the live link addresses.
    [Fact]
    public async Task Build_OnARedeliveryUnderTheSameKey_KeepsTheArchive()
    {
        var request = ARequest();
        await Build().HandleAsync(new BuildDataExportPackageCommand(Actor, request, "same-archive"), default);

        await Build().HandleAsync(new BuildDataExportPackageCommand(Actor, request, "same-archive"), default);

        Assert.Empty(_store.Deleted);
    }

    // Owner ruling on #4539: a failed package hands the request to the operator queue, and the automated
    // path does not re-enter around that. Nothing to deliver, and the archive must not be left behind.
    [Fact]
    public async Task Build_AfterAFailure_DeliversNothingAndCollectsTheArchive()
    {
        var request = ARequest();
        await new FailDataExportPackageHandler(_packages)
            .HandleAsync(new FailDataExportPackageCommand(Actor, request, "crm.did_not_answer"), default);

        var built = await Build().HandleAsync(new BuildDataExportPackageCommand(Actor, request, "late-archive"), default);

        Assert.Null(built);
        Assert.Equal(["late-archive"], _store.Deleted);
    }

    // ADR-0011's rule, and the one the column name cannot enforce: what is stored is a KEY the store
    // resolves, never an address anybody can follow. A URL would reach the dossier with no delivery link
    // in front of it and would outlive the link's seven days.
    [Fact]
    public async Task Build_WithAUrlInsteadOfAStorageKey_Refuses()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Build().HandleAsync(
                new BuildDataExportPackageCommand(Actor, ARequest(), "https://bucket.example.com/dossier.zip"), default));

        Assert.Equal("privacy.export_artifact_ref_must_not_be_a_url", error.Message);
    }

    // Fail is reachable from Built — a notification the transport rejected — so a failed package can be
    // holding a perfectly well-formed link. Answering with it would put an automated re-send and the
    // operator's own manual send in flight at once, which is the state the owner ruling removes.
    [Fact]
    public async Task Build_AfterADeliveryFailure_StillDeliversNothing()
    {
        var request = ARequest();
        var built = await Build().HandleAsync(new BuildDataExportPackageCommand(Actor, request, "archive"), default);
        await new FailDataExportPackageHandler(_packages)
            .HandleAsync(new FailDataExportPackageCommand(Actor, request, "notification.rejected"), default);

        var again = await Build().HandleAsync(new BuildDataExportPackageCommand(Actor, request, "second-archive"), default);

        Assert.NotNull(built!.Token);
        Assert.Null(again);
        Assert.Equal(["second-archive"], _store.Deleted);
    }

    // The index fired: a concurrent delivery began its package between this handler's read and its write.
    // Letting that propagate would strand THIS attempt's dossier in the bucket — the outbox retry assembles
    // a third one under a new key, and only that one is ever recognised as redundant.
    [Fact]
    public async Task Build_LosingTheRaceToTheUniqueIndex_AnswersWithTheWinnerAndCollectsItsOwnArchive()
    {
        var request = ARequest();
        var winner = await Build().HandleAsync(new BuildDataExportPackageCommand(Actor, request, "winner-archive"), default);

        // The loser read before the winner committed, so it sees no package and goes on to insert.
        _packages.HideNextFindByRequest = true;
        _packages.FailNextSaveAsDuplicate = true;

        var loser = await Build().HandleAsync(new BuildDataExportPackageCommand(Actor, request, "loser-archive"), default);

        Assert.Equal(winner!.Token, loser!.Token);
        Assert.Equal("winner-archive", loser.ArtifactRef);
        Assert.Equal(["loser-archive"], _store.Deleted);
    }

    [Fact]
    public async Task Build_WithoutAnArtifactReference_Refuses()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Build().HandleAsync(new BuildDataExportPackageCommand(Actor, ARequest(), "  "), default));

        Assert.Equal("privacy.export_artifact_ref_required", error.Message);
    }

    [Fact]
    public async Task Fail_WithNoPackageYet_RecordsOneSoTheOperatorSeesTheReason()
    {
        var request = ARequest();

        await new FailDataExportPackageHandler(_packages)
            .HandleAsync(new FailDataExportPackageCommand(Actor, request, "payments.did_not_answer"), default);

        var package = Assert.Single(_packages.Stored);
        Assert.Equal(DataExportPackageStatus.Failed, package.Status);
        Assert.Equal("payments.did_not_answer", package.FailureReason);
        Assert.Equal(request, package.PrivacyRequestId);
    }

    // A first send succeeds, the outbox redelivers, the second send is rejected. The obligation is
    // already discharged and a late failure must not un-discharge it — decided in the aggregate.
    [Fact]
    public async Task Fail_AfterDelivery_LeavesThePackageDelivered()
    {
        var request = ARequest();
        var built = await Build().HandleAsync(new BuildDataExportPackageCommand(Actor, request, "archive"), default);
        await new RecordDataExportPackageDeliveredHandler(_packages)
            .HandleAsync(new RecordDataExportPackageDeliveredCommand(built!.PackageId), default);

        await new FailDataExportPackageHandler(_packages)
            .HandleAsync(new FailDataExportPackageCommand(Actor, request, "notification.rejected"), default);

        Assert.Equal(DataExportPackageStatus.Delivered, _packages.Stored.Single().Status);
    }

    [Fact]
    public async Task RecordDelivered_IsIdempotentOnRedelivery()
    {
        var built = await Build().HandleAsync(new BuildDataExportPackageCommand(Actor, ARequest(), "archive"), default);
        var handler = new RecordDataExportPackageDeliveredHandler(_packages);

        await handler.HandleAsync(new RecordDataExportPackageDeliveredCommand(built!.PackageId), default);
        await handler.HandleAsync(new RecordDataExportPackageDeliveredCommand(built.PackageId), default);

        var package = _packages.Stored.Single();
        Assert.Equal(DataExportPackageStatus.Delivered, package.Status);
    }

    [Fact]
    public async Task RecordDelivered_ForAPackageThatIsNotThere_Refuses()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RecordDataExportPackageDeliveredHandler(_packages)
                .HandleAsync(new RecordDataExportPackageDeliveredCommand(DataExportPackageId.New()), default));

        Assert.Equal("privacy.export_package_not_found", error.Message);
    }

    [Fact]
    public async Task ConsumeLink_SpendsOneUseAndAnswersWithTheArchiveKey()
    {
        var built = await Build().HandleAsync(new BuildDataExportPackageCommand(Actor, ARequest(), "archive"), default);

        var reference = await new ConsumeDataExportLinkHandler(_packages)
            .HandleAsync(new ConsumeDataExportLinkCommand(built!.PackageId, built.Token), default);

        Assert.Equal("archive", reference);
        Assert.Equal(1, _packages.Stored.Single().DeliveryLink!.Value.UseCount);
    }

    // A wrong token and an unknown package answer with the SAME key, deliberately: distinguishing them
    // would tell a guesser which half of their guess was right.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConsumeLink_WithAWrongTokenOrAnUnknownPackage_RefusesTheSameWay(bool packageExists)
    {
        var built = await Build().HandleAsync(new BuildDataExportPackageCommand(Actor, ARequest(), "archive"), default);
        var packageId = packageExists ? built!.PackageId : DataExportPackageId.New();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ConsumeDataExportLinkHandler(_packages)
                .HandleAsync(new ConsumeDataExportLinkCommand(packageId, "not-the-token"), default));

        Assert.Equal("privacy.export_link_invalid", error.Message);
        Assert.Equal(0, _packages.Stored.Single().DeliveryLink!.Value.UseCount);
    }

    [Fact]
    public async Task ConsumeLink_PastTheUseBudget_RefusesAsExhausted()
    {
        var built = await Build().HandleAsync(new BuildDataExportPackageCommand(Actor, ARequest(), "archive"), default);
        var handler = new ConsumeDataExportLinkHandler(_packages);
        var command = new ConsumeDataExportLinkCommand(built!.PackageId, built.Token);

        for (var use = 0; use < DataExportDeliveryLink.UseBudget; use++)
            await handler.HandleAsync(command, default);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(command, default));
        Assert.Equal("privacy.export_link_exhausted", error.Message);
    }

    // The retry exists for two simultaneous downloads, not for a database that will not accept a write.
    // Losing every attempt has to end, and end with a key of its own rather than as a silent success.
    [Fact]
    public async Task ConsumeLink_LosingEveryRace_GivesUpRatherThanSpinning()
    {
        var built = await Build().HandleAsync(new BuildDataExportPackageCommand(Actor, ARequest(), "archive"), default);
        _packages.LoseNextSaves = 99;

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ConsumeDataExportLinkHandler(_packages)
                .HandleAsync(new ConsumeDataExportLinkCommand(built!.PackageId, built.Token), default));

        Assert.Equal("privacy.export_link_contended", error.Message);
        // Three, not two: the attempt it gives up on is discarded as well, so no audit record for a
        // download nobody made is left behind for the next commit in this scope to write.
        Assert.Equal(3, _packages.ReReads);
    }

    [Fact]
    public async Task ConsumeLink_AfterOneLostRace_StillSucceeds()
    {
        var built = await Build().HandleAsync(new BuildDataExportPackageCommand(Actor, ARequest(), "archive"), default);
        _packages.LoseNextSaves = 1;

        var reference = await new ConsumeDataExportLinkHandler(_packages)
            .HandleAsync(new ConsumeDataExportLinkCommand(built!.PackageId, built.Token), default);

        Assert.Equal("archive", reference);
        Assert.Equal(1, _packages.ReReads);
    }

    // #12191 — a moment inside (or past) the window of a package built with the real clock, read off the package
    // itself so the test reads no clock.
    private async Task<DateTimeOffset> ExpiryOfAsync(DataExportPackageId id) =>
        (await _packages.FindByIdAsync(id, default))!.DeliveryLink!.Value.ExpiresAtUtc;

    [Fact]
    public async Task TakeOwn_ByTheActor_AnswersWithTheArchive_AndDeliversIt()
    {
        var built = await Build().HandleAsync(new BuildDataExportPackageCommand(Actor, ARequest(), "archive"), default);
        var inside = await ExpiryOfAsync(built!.PackageId) - TimeSpan.FromMinutes(1);

        var reference = await new TakeOwnDataExportHandler(_packages)
            .HandleAsync(new TakeOwnDataExportCommand(Actor, built.PackageId, inside), default);

        Assert.Equal("archive", reference);
        Assert.Equal(DataExportPackageStatus.Delivered, (await _packages.FindByIdAsync(built.PackageId, default))!.Status);
    }

    [Fact]
    public async Task TakeOwn_BySomebodyElse_RefusesLikeAWrongToken()
    {
        var built = await Build().HandleAsync(new BuildDataExportPackageCommand(Actor, ARequest(), "archive"), default);
        var inside = await ExpiryOfAsync(built!.PackageId) - TimeSpan.FromMinutes(1);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => new TakeOwnDataExportHandler(_packages)
            .HandleAsync(new TakeOwnDataExportCommand(new PlatformActorId(Guid.NewGuid()), built.PackageId, inside), default));

        Assert.Equal("privacy.export_link_invalid", refused.Message);
    }

    [Fact]
    public async Task TakeOwn_AfterOneLostRace_StillServesTheArchive()
    {
        var built = await Build().HandleAsync(new BuildDataExportPackageCommand(Actor, ARequest(), "archive"), default);
        var inside = await ExpiryOfAsync(built!.PackageId) - TimeSpan.FromMinutes(1);
        _packages.LoseNextSaves = 1;

        var reference = await new TakeOwnDataExportHandler(_packages)
            .HandleAsync(new TakeOwnDataExportCommand(Actor, built.PackageId, inside), default);

        Assert.Equal("archive", reference);
        Assert.Equal(1, _packages.ReReads);
    }

    [Fact]
    public async Task MyExport_IsTheOneStillInItsWindow_AndNothingAfterIt()
    {
        var built = await Build().HandleAsync(new BuildDataExportPackageCommand(Actor, ARequest(), "archive"), default);
        var expires = await ExpiryOfAsync(built!.PackageId);
        var query = new GetMyDataExportQueryHandler(_packages);

        var mine = await query.HandleAsync(new GetMyDataExportQuery(Actor, expires - TimeSpan.FromMinutes(1)), default);
        var someoneElses = await query.HandleAsync(new GetMyDataExportQuery(new PlatformActorId(Guid.NewGuid()), expires - TimeSpan.FromMinutes(1)), default);
        var after = await query.HandleAsync(new GetMyDataExportQuery(Actor, expires + TimeSpan.FromMinutes(1)), default);

        Assert.Equal(built.PackageId.Value, mine?.PackageId);
        Assert.Equal(expires, mine?.AvailableUntilUtc);
        Assert.Null(someoneElses);
        Assert.Null(after);
    }

    // The token is minted once and afterwards only ever compared against. A read surface that returned it
    // would be a second way to reach the dossier, so the DTO is asserted field by field for its absence.
    [Fact]
    public async Task TheQuery_DescribesTheLinkWithoutHandingBackItsToken()
    {
        var request = ARequest();
        var built = await Build().HandleAsync(new BuildDataExportPackageCommand(Actor, request, "archive"), default);

        var dto = await new GetDataExportPackageByIdQueryHandler(_packages)
            .HandleAsync(new GetDataExportPackageByIdQuery(built!.PackageId), default);

        Assert.NotNull(dto);
        Assert.Equal(nameof(DataExportPackageStatus.Built), dto.Status);
        Assert.Equal(request.Value, dto.PrivacyRequestId);
        Assert.Equal(DataExportDeliveryLink.UseBudget, dto.LinkMaxUses);
        Assert.Equal(0, dto.LinkUseCount);
        Assert.DoesNotContain(
            built.Token,
            $"{dto.ArtifactRef}|{dto.Status}|{dto.FailureReason}|{dto.PackageId}|{dto.ActorId}|{dto.PrivacyRequestId}",
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheQuery_ForAPackageThatIsNotThere_AnswersNull()
    {
        var dto = await new GetDataExportPackageByIdQueryHandler(_packages)
            .HandleAsync(new GetDataExportPackageByIdQuery(DataExportPackageId.New()), default);

        Assert.Null(dto);
    }
}
