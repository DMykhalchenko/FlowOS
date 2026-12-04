// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.Media;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;

namespace FlowOS.Web.Media;

/// <summary>
/// The operator's sweep of person-scoped (<c>p.</c>) media files that no stored row names any more (#12136): avatars
/// replaced or removed before #12135 deleted the old file, kept after the person asked to be erased. A dry run by
/// default; a delete only when the operator asks, one audit entry per file, attributed to the person it belonged to.
/// </summary>
public sealed class PlatformMediaOrphanSweep(
    IMediaStore store,
    IMediaReferenceScanner scanner,
    OperatorAuditTrail audit,
    IOperatorAuditRepository auditRepository,
    TimeProvider clock,
    ILogger<PlatformMediaOrphanSweep> logger)
{
    public const string KeyPrefix = "p.";

    // An upload writes the file first and its pointer after; a key younger than this may simply not have its row yet.
    public static readonly TimeSpan MinimumAge = TimeSpan.FromMinutes(15);

    public async Task<PlatformMediaOrphanReport> RunAsync(
        OperatorContext @operator, bool delete, string? reason, CancellationToken cancellationToken)
    {
        if (delete && string.IsNullOrWhiteSpace(reason))
            throw new InvalidOperationException("media.sweep_reason_required");

        var cutoff = clock.GetUtcNow() - MinimumAge;
        var stored = new List<StoredMediaAsset>();
        await foreach (var asset in store.ListAsync(KeyPrefix, cancellationToken).ConfigureAwait(false))
            stored.Add(asset);

        // Listed BEFORE the scan: a row written while the scan runs can only name a key that is already listed and
        // recent (an upload mints a new key), and the age floor keeps that one.
        var referenced = await scanner.FindReferencedKeysAsync(KeyPrefix, cancellationToken).ConfigureAwait(false);

        var plan = PlatformMediaOrphanPlan.Of(stored, referenced, cutoff);
        var deleted = 0;
        if (delete)
        {
            foreach (var orphan in plan.Orphans)
            {
                // The entry is saved FIRST: a delete cannot be undone, so the failure it may leave is an entry for a file whose
                // delete then failed (the next run finds it again), never a file gone with no entry.
                audit.StageChange(
                    @operator, OperatorAuditActions.MediaOrphansDelete, OperatorAuditSubjectKind.User, orphan.OwnerId, null,
                    $"{reason!.Trim()} · {orphan.Key}");
                await auditRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                await store.DeleteAsync(MediaRef.From(orphan.Key), cancellationToken).ConfigureAwait(false);
                deleted++;
            }

            logger.LogInformation("Platform media orphan sweep deleted {Deleted} of {Listed} files", deleted, stored.Count);
        }

        return new PlatformMediaOrphanReport(
            stored.Count, plan.TooRecent, plan.Unrecognised, plan.Referenced, plan.ReferencedBy, plan.Orphans, delete, deleted);
    }
}
