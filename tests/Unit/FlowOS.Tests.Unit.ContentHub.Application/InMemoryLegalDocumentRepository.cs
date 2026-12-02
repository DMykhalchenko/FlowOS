using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.ContentHub.Application;

/// <summary>
/// An in-memory <see cref="ILegalDocumentRepository"/> that also records WHEN it was saved.
/// </summary>
/// <remarks>
/// The save log is the point, not a convenience. The publish path's whole claim is that superseding the
/// old version and publishing the new one land in ONE transaction, and at this layer one transaction is
/// one <c>SaveChangesAsync</c>. A fake that silently accepts any number of saves would let the two-step
/// version — the one that leaves the platform with no published policy, or raises a raw 23505 — pass
/// every assertion about the resulting state.
/// </remarks>
internal sealed class InMemoryLegalDocumentRepository : ILegalDocumentRepository
{
    private readonly List<LegalDocument> _documents;

    public InMemoryLegalDocumentRepository(params LegalDocument[] documents) => _documents = [.. documents];

    public int SaveCount { get; private set; }

    /// <summary>Status of every document at each save, so a test can see what a save actually committed.</summary>
    public List<IReadOnlyList<(int Version, LegalDocumentStatus Status)>> SaveSnapshots { get; } = [];

    // Projects off the same in-memory list FindPublishedAsync reads, so the fake cannot answer the two
    // questions differently the way two independent stubs would.
    public Task<PublishedLegalEdition?> FindPublishedEditionAsync(LegalDocumentKind kind, CancellationToken ct)
        => FindPublishedAsync(kind, ct).ContinueWith(
            t => t.Result is { EffectiveFrom: { } from } d
                ? new PublishedLegalEdition(d.Id.Value, d.Version.Value, from)
                : null,
            ct, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

    public Task<LegalDocument?> FindPublishedAsync(LegalDocumentKind kind, CancellationToken ct) =>
        Task.FromResult(_documents.SingleOrDefault(d => d.Kind == kind && d.Status == LegalDocumentStatus.Published));

    public Task<LegalDocument?> FindAnnouncedAsync(LegalDocumentKind kind, CancellationToken ct) =>
        Task.FromResult(_documents.SingleOrDefault(d => d.Kind == kind && d.Status == LegalDocumentStatus.Announced));

    public Task<IReadOnlyList<LegalDocument>> GetAnnouncedDueAsync(DateTimeOffset now, int batchSize, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<LegalDocument>>(
            [.. _documents.Where(d => d.Status == LegalDocumentStatus.Announced && d.EffectiveFrom <= now).OrderBy(d => d.EffectiveFrom).Take(batchSize)]);

    public Task<LegalDocument?> FindAsync(LegalDocumentKind kind, DocumentVersion version, CancellationToken ct) =>
        Task.FromResult(_documents.SingleOrDefault(d => d.Kind == kind && d.Version == version));

    public Task<LegalDocument?> FindDraftAsync(LegalDocumentKind kind, CancellationToken ct) =>
        Task.FromResult(_documents.SingleOrDefault(d => d.Kind == kind && d.Status == LegalDocumentStatus.Draft));

    public Task<LegalDocument?> FindByIdAsync(LegalDocumentId id, CancellationToken ct) =>
        Task.FromResult(_documents.SingleOrDefault(d => d.Id == id));

    public Task<IReadOnlyList<LegalDocument>> ListAsync(LegalDocumentKind kind, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<LegalDocument>>(
            [.. _documents.Where(d => d.Kind == kind).OrderByDescending(d => d.Version.Value)]);

    public Task AddAsync(LegalDocument document, CancellationToken ct)
    {
        _documents.Add(document);
        return Task.CompletedTask;
    }

    /// <summary>How many transactions were opened, and whether each save happened inside one.</summary>
    public int TransactionCount { get; private set; }

    public List<bool> SavesInsideATransaction { get; } = [];

    private bool _inTransaction;

    public Task SaveChangesAsync(CancellationToken ct)
    {
        SaveCount++;
        SavesInsideATransaction.Add(_inTransaction);
        SaveSnapshots.Add([.. _documents.Select(d => (d.Version.Value, d.Status))]);
        return Task.CompletedTask;
    }

    // Records the boundary rather than simulating one — an in-memory fake cannot roll anything back, and
    // pretending otherwise would let a test claim atomicity a real database never granted. What it CAN
    // prove is the thing that actually broke: that the supersede and the publish are two ordered saves
    // inside a single transaction. The rollback itself is proved against real Postgres in
    // LegalDocumentPublishTransactionTests.
    public async Task ExecuteInTransactionAsync(Func<CancellationToken, Task> work, CancellationToken ct)
    {
        TransactionCount++;
        _inTransaction = true;
        try { await work(ct).ConfigureAwait(false); }
        finally { _inTransaction = false; }
    }
}
