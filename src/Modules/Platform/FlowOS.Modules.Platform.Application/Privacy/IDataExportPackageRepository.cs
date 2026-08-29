// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Modules.Platform.Application.Privacy;

public interface IDataExportPackageRepository
{
    Task<DataExportPackage?> FindByIdAsync(DataExportPackageId id, CancellationToken cancellationToken);

    /// <summary>The at-most-one package for a request — the handler-side half of that rule (#4617).</summary>
    /// <remarks>
    /// The other half is a unique index on the column, because <c>DataExportRequested</c> is delivered at
    /// least once and two concurrent deliveries would each find nothing here, each begin, and leave the
    /// actor with two assembled dossiers and two live links. This read is what makes the common case
    /// quiet; the index is what makes the race safe.
    /// </remarks>
    Task<DataExportPackage?> FindByRequestAsync(PrivacyRequestId requestId, CancellationToken cancellationToken);

    Task AddAsync(DataExportPackage package, CancellationToken cancellationToken);

    /// <summary>Every package still holding an archive whose delivery link has expired — the sweep's population (#4666).</summary>
    /// <remarks>
    /// Not a listing of the store, which <see cref="IPrivacyExportStore"/> deliberately has no operation
    /// for (#4539) — the keys the sweep acts on come from this table, never from the bucket.
    /// </remarks>
    Task<IReadOnlyList<DataExportPackage>> GetExpiredWithArtifactAsync(
        DateTimeOffset now, int batchSize, CancellationToken cancellationToken);

    /// <summary>Every package for one actor still holding an archive — the Art. 17 erasure population (#4666).</summary>
    /// <remarks>
    /// Unlike <see cref="GetExpiredWithArtifactAsync"/> this ignores link expiry: an actor being erased
    /// takes their export with them whether or not its link has run out.
    /// </remarks>
    Task<IReadOnlyList<DataExportPackage>> GetWithArtifactByActorAsync(
        PlatformActorId actorId, CancellationToken cancellationToken);

    /// <summary>Every Built package whose delivery has had no verdict for longer than the stall timeout (#4668).</summary>
    /// <remarks>
    /// Ordinarily a package reaches Delivered or Failed within moments of Build — the notification is
    /// requested in the same handler call. A Built package this old means no verdict is coming: the
    /// notification transport is not configured, or a dispatcher died mid-flight. Either way the request
    /// stays open with a complete dossier already sitting in the bucket and nothing recording that fact.
    /// </remarks>
    Task<IReadOnlyList<DataExportPackage>> GetStalledBuiltAsync(
        DateTimeOffset builtBefore, int batchSize, CancellationToken cancellationToken);

    /// <summary>Read the package again, as it now stands, discarding what the caller was holding.</summary>
    /// <remarks>
    /// Exists for one caller: the consume handler retrying after it lost the optimistic-concurrency race.
    /// The loser must see the WINNER's use count before it tries again — asking for the package a second
    /// time would hand back the same tracked instance with the same stale count, and the retry would lose
    /// forever for the same reason. It answers with a NEW package rather than refreshing the one it was
    /// given, and the caller has to use what it hands back; null means the row is gone.
    /// </remarks>
    Task<DataExportPackage?> ReReadAsync(DataExportPackage package, CancellationToken cancellationToken);

    /// <summary>Commit, or throw. A lost optimistic-concurrency race throws like anything else.</summary>
    /// <remarks>
    /// The default, and what every caller but one wants. Each of those callers runs from an outbox handler,
    /// and the outbox delivers at least once — so a throw is retried and the aggregate's own idempotence
    /// makes the retry a no-op or a repeat of the same decision. Answering a lost race with a quiet
    /// <c>false</c> nobody looks at is what would actually lose the write: the events raised for it went
    /// into the same failed commit, the outbox marks the message handled, and a GDPR obligation stays open
    /// with nothing anywhere recording that anything went wrong.
    /// </remarks>
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>Commit; <c>false</c> when the write lost the row's optimistic-concurrency race.</summary>
    /// <remarks>
    /// <para>For the one caller that can do something better than fail: consuming a delivery link, where a
    /// lost race means somebody else spent a use and the right answer is to re-read and ask again. The same
    /// contract <c>TelegramLinkCodeRepository</c> carries. Every other failure still throws.</para>
    ///
    /// <para>A losing attempt has already produced events: the outbox interceptor drains them during
    /// <c>SavingChanges</c>, so by the time the concurrency exception is raised, rows describing a use that
    /// did NOT happen are sitting in the change tracker, and the next commit in this scope would write them
    /// alongside the real one — over-counting the very audit trail the retry exists to keep exact. Dropping
    /// them is part of answering <c>false</c>, not something the caller can be asked to remember.</para>
    /// </remarks>
    Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken);
}
