// SPDX-License-Identifier: Apache-2.0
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

    /// <summary>Throw away everything a losing attempt produced, and re-read the package as it now is.</summary>
    /// <remarks>
    /// <para>Exists for one caller: <see cref="ConsumeDataExportLinkHandler"/> retrying after it lost the
    /// optimistic-concurrency race. It has to do BOTH halves. The loser must see the WINNER's use count —
    /// asking the repository for the package again would hand back the same tracked instance with the same
    /// stale count, and the retry would lose forever for the same reason.</para>
    ///
    /// <para>And the losing attempt already produced an event. The outbox interceptor drains domain events
    /// during <c>SavingChanges</c>, so by the time the concurrency exception is raised the rows for the use
    /// that did NOT happen are sitting in the change tracker, and the retry's commit would write them
    /// alongside the real one — over-counting the very audit trail the retry exists to keep exact.</para>
    ///
    /// <para>It answers with a NEW package rather than refreshing the one it was given, and the caller has
    /// to use what it hands back. Null means the row is gone.</para>
    /// </remarks>
    Task<DataExportPackage?> DiscardFailedAttemptAsync(DataExportPackage package, CancellationToken cancellationToken);

    /// <summary>Commit; <c>false</c> when the write lost the row's optimistic-concurrency race.</summary>
    /// <remarks>
    /// The same contract <c>TelegramLinkCodeRepository</c> carries, and for the same reason: a lost race
    /// is not an error, it is a fact the caller has to act on. Every other failure still throws.
    /// </remarks>
    Task<bool> SaveChangesAsync(CancellationToken cancellationToken);
}
