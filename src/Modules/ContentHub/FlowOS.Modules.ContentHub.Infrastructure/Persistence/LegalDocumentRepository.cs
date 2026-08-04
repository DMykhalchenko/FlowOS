using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.ContentHub.Infrastructure.Persistence;

public sealed class LegalDocumentRepository : ILegalDocumentRepository
{
    private readonly ContentHubPlatformDbContext _db;
    public LegalDocumentRepository(ContentHubPlatformDbContext db) => _db = db;

    // Translations are ordered by locale so the query handler's last-resort "any translation" fallback
    // is deterministic. Unordered, which language an unmatched reader gets would be left to Postgres's
    // row order — stable in practice until the day it is not.
    public Task<LegalDocument?> FindPublishedAsync(LegalDocumentKind kind, CancellationToken ct)
        => _db.LegalDocuments
              .Include(d => d.Translations.OrderBy(t => t.Locale))
              .FirstOrDefaultAsync(d => d.Kind == kind && d.Status == LegalDocumentStatus.Published, ct);

    public Task<LegalDocument?> FindAsync(LegalDocumentKind kind, DocumentVersion version, CancellationToken ct)
        => _db.LegalDocuments
              .Include(d => d.Translations.OrderBy(t => t.Locale))
              .FirstOrDefaultAsync(d => d.Kind == kind && d.Version == version, ct);

    public Task<LegalDocument?> FindDraftAsync(LegalDocumentKind kind, CancellationToken ct)
        => _db.LegalDocuments
              .Include(d => d.Translations.OrderBy(t => t.Locale))
              .FirstOrDefaultAsync(d => d.Kind == kind && d.Status == LegalDocumentStatus.Draft, ct);

    public Task<LegalDocument?> FindByIdAsync(LegalDocumentId id, CancellationToken ct)
        => _db.LegalDocuments
              .Include(d => d.Translations.OrderBy(t => t.Locale))
              .FirstOrDefaultAsync(d => d.Id == id, ct);

    public async Task<IReadOnlyList<LegalDocument>> ListAsync(LegalDocumentKind kind, CancellationToken ct)
        => await _db.LegalDocuments
                    .Include(d => d.Translations.OrderBy(t => t.Locale))
                    .Where(d => d.Kind == kind)
                    .OrderByDescending(d => d.Version)
                    .ToListAsync(ct)
                    .ConfigureAwait(false);

    public async Task AddAsync(LegalDocument document, CancellationToken ct)
        => await _db.LegalDocuments.AddAsync(document, ct).ConfigureAwait(false);

    /// <summary>
    /// Saves, translating a unique-index violation into the domain refusal it actually is.
    /// </summary>
    /// <remarks>
    /// The handlers check for a conflicting row before they write, which settles the single-threaded
    /// case. It cannot settle the concurrent one: two publishes (or one double-submitted button) both
    /// read the same current version, and the loser hits <c>uq_legal_documents_kind_published</c> at
    /// COMMIT time — the check-then-act window is unavoidable without a lock, and locking a table for a
    /// rare administrative action buys less than it costs. What is NOT acceptable is the shape of the
    /// failure: an untranslated <c>DbUpdateException</c> carrying a Postgres constraint name reaches the
    /// UI as a technical string in front of a person (AGENTS.md), and the caller cannot tell it apart
    /// from a genuine fault. This is the infrastructure layer, which is where knowing what 23505 means
    /// belongs — the Application layer above it sees the same dot-namespaced key as any other refusal.
    /// </remarks>
    public async Task SaveChangesAsync(CancellationToken ct)
    {
        try
        {
            await _db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (UniqueViolation(ex) is { } constraint)
        {
            throw new InvalidOperationException(DomainErrorFor(constraint), ex);
        }
    }

    private static string? UniqueViolation(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg
            ? pg.ConstraintName
            : null;

    // A constraint this method does not know is still a conflict a human caused, so it gets a refusal
    // rather than falling through to the raw exception — the alternative is that adding an index later
    // silently reopens the hole this method exists to close.
    private static string DomainErrorFor(string? constraintName) => constraintName switch
    {
        "uq_legal_documents_kind_published" => "legal.concurrent_publish",
        "uq_legal_documents_kind_version" => "legal.draft_already_exists",
        "uq_legal_document_translations_document_locale" => "legal.translation_conflict",
        _ => "legal.concurrent_change",
    };

    public async Task ExecuteInTransactionAsync(Func<CancellationToken, Task> work, CancellationToken ct)
    {
        // An ambient transaction already covers the work — joining it rather than nesting, since Npgsql
        // has no nested transactions and starting a second one would throw.
        if (_db.Database.CurrentTransaction is not null)
        {
            await work(ct).ConfigureAwait(false);
            return;
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        await work(ct).ConfigureAwait(false);
        await transaction.CommitAsync(ct).ConfigureAwait(false);
        // No catch: disposing an uncommitted transaction rolls it back, and swallowing the exception
        // here would hide the reason the publish failed from the caller that has to report it.
    }
}
