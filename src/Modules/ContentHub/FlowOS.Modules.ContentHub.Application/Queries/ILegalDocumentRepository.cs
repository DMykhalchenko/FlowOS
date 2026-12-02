// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Application.Queries;

/// <summary>Which edition of an instrument is in force: enough to cite it, not enough to render it.</summary>
public sealed record PublishedLegalEdition(Guid DocumentId, int Version, DateTimeOffset EffectiveFrom);

public interface ILegalDocumentRepository
{
    /// <summary>The single currently-published version of a kind, or null if none has been published.</summary>
    Task<LegalDocument?> FindPublishedAsync(LegalDocumentKind kind, CancellationToken ct);

    /// <summary>The version of a kind that is announced and waits for its date, or null. At most one (a partial unique index).</summary>
    Task<LegalDocument?> FindAnnouncedAsync(LegalDocumentKind kind, CancellationToken ct);

    /// <summary>Announced versions whose date of effect has come, oldest date first, at most <paramref name="batchSize"/>.</summary>
    Task<IReadOnlyList<LegalDocument>> GetAnnouncedDueAsync(DateTimeOffset now, int batchSize, CancellationToken ct);

    /// <summary>
    /// The published version's IDENTITY only — no translations, no body text. For a caller that needs to
    /// cite which edition is in force (a consent record, a checkout disclosure) rather than render it.
    /// </summary>
    /// <remarks>
    /// Exists because <see cref="FindPublishedAsync"/> eagerly loads every locale's full Markdown body, and
    /// a caller reading two integers off that is loading the entire instrument to do it — on every page
    /// render and every purchase. Returns null when nothing of this kind is published.
    /// </remarks>
    Task<PublishedLegalEdition?> FindPublishedEditionAsync(LegalDocumentKind kind, CancellationToken ct);

    /// <summary>
    /// A specific version, whatever its status. Exists so a consent record can resolve the exact text
    /// that was accepted, including after it has been superseded.
    /// </summary>
    Task<LegalDocument?> FindAsync(LegalDocumentKind kind, DocumentVersion version, CancellationToken ct);

    /// <summary>
    /// The draft of a kind, if one is being authored. At most one can exist: a second would collide on
    /// the (Kind, Version) unique index, so this returning null is what makes drafting a new version safe.
    /// </summary>
    Task<LegalDocument?> FindDraftAsync(LegalDocumentKind kind, CancellationToken ct);

    /// <summary>By identity, whatever the status — how an authoring surface addresses a specific row.</summary>
    Task<LegalDocument?> FindByIdAsync(LegalDocumentId id, CancellationToken ct);

    /// <summary>
    /// Every version of a kind, newest first, superseded ones included. The superseded ones are the
    /// point: a consent record must resolve to the exact text that was accepted, forever.
    /// </summary>
    Task<IReadOnlyList<LegalDocument>> ListAsync(LegalDocumentKind kind, CancellationToken ct);

    Task AddAsync(LegalDocument document, CancellationToken ct);

    Task SaveChangesAsync(CancellationToken ct);

    /// <summary>
    /// Runs <paramref name="work"/> inside one database transaction, committing if it completes and
    /// rolling back if it throws.
    /// </summary>
    /// <remarks>
    /// Needed because at most one Published version per kind is a PARTIAL UNIQUE INDEX, and Postgres
    /// checks an index immediately — not at commit. So the supersede and the publish must be two ordered
    /// statements (supersede first), which a single <c>SaveChangesAsync</c> cannot guarantee: EF chooses
    /// the order of its UPDATEs, and it chose differently on two consecutive runs of the same test.
    /// Ordering comes from two saves; atomicity comes from this transaction. The Application layer
    /// decides WHAT happens inside; the repository owns how the transaction is made.
    ///
    /// <para><b>A rollback restores the database, not the change tracker.</b> The publish guards fire
    /// AFTER the supersede has been saved, so a refused publish leaves the tracked current version
    /// reading <c>Superseded</c> while its row still reads <c>Published</c>. In Blazor Server a
    /// <c>DbContext</c> is circuit-scoped, so a caller that keeps one across operations would then read
    /// the phantom state back and fail its next publish with <c>legal.invalid_status_transition</c> for
    /// a reason no log explains. The Web client must therefore resolve this repository from a fresh
    /// child scope per operation (ADR-0014, enforced by <c>WebClientScopeIsolationGuardTests</c>) — which
    /// is required of every Web client anyway, and is what makes this residual harmless rather than a
    /// hazard each caller has to remember.</para>
    /// </remarks>
    Task ExecuteInTransactionAsync(Func<CancellationToken, Task> work, CancellationToken ct);
}
