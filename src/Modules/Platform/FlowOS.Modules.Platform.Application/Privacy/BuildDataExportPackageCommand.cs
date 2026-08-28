// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Modules.Platform.Application.Privacy;

/// <summary>
/// The assembled archive is in the store; record it and mint the link it will be handed over with (#4617).
/// </summary>
/// <remarks>
/// <see cref="ArtifactRef"/> is the key the caller already stored the bytes under, never a URL and never
/// something the caller made up: <see cref="PrivacyExportArtifact.NewReference"/> generates it.
/// </remarks>
public sealed record BuildDataExportPackageCommand(
    PlatformActorId ActorId,
    PrivacyRequestId RequestId,
    string ArtifactRef);

/// <summary>What the caller needs to send the person their link — the token included, this once.</summary>
public sealed record BuiltDataExportPackage(
    DataExportPackageId PackageId,
    string ArtifactRef,
    string Token,
    DateTimeOffset ExpiresAtUtc);

public sealed class BuildDataExportPackageHandler
{
    private readonly IDataExportPackageRepository _packages;
    private readonly IPrivacyExportStore _store;

    public BuildDataExportPackageHandler(IDataExportPackageRepository packages, IPrivacyExportStore store)
    {
        _packages = packages;
        _store = store;
    }

    /// <summary>
    /// Returns <c>null</c> when there is nothing to deliver — the request already belongs to a human.
    /// </summary>
    /// <remarks>
    /// <para>Three outcomes, and the two unusual ones both come from at-least-once outbox delivery of
    /// <c>DataExportRequested</c>: assembly can run a second time, having already run once.</para>
    ///
    /// <para><b>Already built or delivered:</b> the person's link is live and this call must not mint a
    /// second one, so the existing package answers. <b>Anything else</b> — a failed package, or one still
    /// being assembled — has no link to hand over: <c>Fail</c> gave the request back to the operator queue
    /// (the owner ruling on #4539), and re-entering the automated path around that would put an automated
    /// send and the operator's own manual one in flight at once. The test is the STATUS, not whether the
    /// fields happen to be populated, because <c>Fail</c> is reachable from <c>Built</c> — a notification
    /// the transport rejected leaves a failed package holding a perfectly well-formed link.</para>
    ///
    /// <para>In every case but the first the archive this call was handed is now redundant, and it is a
    /// complete personal dossier sitting in a bucket that nothing afterwards knows to collect. Deleting it
    /// here is the only place that knows it is redundant. The ordinal comparison is what stops that
    /// deletion from destroying the LIVE archive when the retry stored its bytes under the same key.</para>
    /// </remarks>
    public async Task<BuiltDataExportPackage?> HandleAsync(
        BuildDataExportPackageCommand command, CancellationToken cancellationToken)
    {
        // The reference's SHAPE is this handler's business, not the aggregate's: the handler is what puts
        // and deletes bytes by this key, while the aggregate only records it. A URL here would be a second,
        // unexpiring way to reach the dossier — one that no delivery-link invariant is in front of — and it
        // would be stored in a column every operator surface displays. So it is refused at the boundary,
        // where the alternative is discovering it at the first download months later.
        if (string.IsNullOrWhiteSpace(command.ArtifactRef))
            throw new InvalidOperationException("privacy.export_artifact_ref_required");

        if (command.ArtifactRef.Contains("://", StringComparison.Ordinal))
            throw new InvalidOperationException("privacy.export_artifact_ref_must_not_be_a_url");

        var now = DateTimeOffset.UtcNow;
        var existing = await _packages.FindByRequestAsync(command.RequestId, cancellationToken).ConfigureAwait(false);

        if (existing is not null)
            return await AnswerWithTheExistingPackageAsync(existing, command.ArtifactRef, cancellationToken)
                .ConfigureAwait(false);

        var package = DataExportPackage.Begin(command.ActorId, command.RequestId, now);
        var link = DataExportDeliveryLink.Issue(DataExportLinkToken.Generate(), now);

        // The decision is the aggregate's: an unusable link and an empty reference are refused there, and
        // this handler adds no second opinion about either.
        package.Build(command.ArtifactRef, link, now);

        await _packages.AddAsync(package, cancellationToken).ConfigureAwait(false);

        try
        {
            await _packages.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message is "privacy.export_package_already_exists")
        {
            // The unique index fired: a concurrent delivery began its package between the read above and
            // this write. Letting it propagate would leave THIS attempt's archive — a whole dossier —
            // behind, because the outbox retry then assembles a third one under a new key and only that
            // one is ever recognised as redundant. So the loser finishes the winner's story instead.
            var winner = await _packages.FindByRequestAsync(command.RequestId, cancellationToken).ConfigureAwait(false);
            if (winner is null)
                throw;

            return await AnswerWithTheExistingPackageAsync(winner, command.ArtifactRef, cancellationToken)
                .ConfigureAwait(false);
        }

        return new BuiltDataExportPackage(package.Id, command.ArtifactRef, link.Token, link.ExpiresAtUtc);
    }

    private async Task<BuiltDataExportPackage?> AnswerWithTheExistingPackageAsync(
        DataExportPackage existing, string redundantRef, CancellationToken cancellationToken)
    {
        var live = existing.Status is DataExportPackageStatus.Built or DataExportPackageStatus.Delivered
            && existing is { ArtifactRef: { } storedRef, DeliveryLink: { } storedLink }
            ? new BuiltDataExportPackage(existing.Id, storedRef, storedLink.Token, storedLink.ExpiresAtUtc)
            : null;

        if (!string.Equals(existing.ArtifactRef, redundantRef, StringComparison.Ordinal))
            await _store.DeleteAsync(redundantRef, cancellationToken).ConfigureAwait(false);

        return live;
    }
}
