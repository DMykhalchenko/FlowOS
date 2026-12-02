// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace FlowOS.Modules.ContentHub.Infrastructure.Persistence;

public sealed class LegalDocumentRepository : ILegalDocumentRepository
{
    private readonly ContentHubPlatformDbContext _db;
    private readonly ILogger<LegalDocumentRepository>? _logger;

    // The logger is optional so a test can construct this against a bare DbContext; DI always supplies
    // one, and the only thing that reads it is the unmapped-constraint branch below.
    public LegalDocumentRepository(ContentHubPlatformDbContext db, ILogger<LegalDocumentRepository>? logger = null)
    {
        _db = db;
        _logger = logger;
    }

    // Translations are ordered by locale so the query handler's last-resort "any translation" fallback
    // is deterministic. Unordered, which language an unmatched reader gets would be left to Postgres's
    // row order — stable in practice until the day it is not.
    public Task<LegalDocument?> FindPublishedAsync(LegalDocumentKind kind, CancellationToken ct)
        => _db.LegalDocuments
              .Include(d => d.Translations.OrderBy(t => t.Locale))
              .FirstOrDefaultAsync(d => d.Kind == kind && d.Status == LegalDocumentStatus.Published, ct);

    public Task<LegalDocument?> FindAnnouncedAsync(LegalDocumentKind kind, CancellationToken ct)
        => _db.LegalDocuments
              .Include(d => d.Translations.OrderBy(t => t.Locale))
              .FirstOrDefaultAsync(d => d.Kind == kind && d.Status == LegalDocumentStatus.Announced, ct);

    public async Task<IReadOnlyList<LegalDocument>> GetAnnouncedDueAsync(DateTimeOffset now, int batchSize, CancellationToken ct)
        => await _db.LegalDocuments
                    .Include(d => d.Translations.OrderBy(t => t.Locale))
                    .Where(d => d.Status == LegalDocumentStatus.Announced && d.EffectiveFrom <= now)
                    .OrderBy(d => d.EffectiveFrom)
                    .ThenBy(d => d.Kind)
                    .Take(batchSize)
                    .ToListAsync(ct)
                    .ConfigureAwait(false);

    // A projection, deliberately not an Include: the caller wants the edition, not the text. AsNoTracking
    // because nothing here is ever written back through this path.
    public Task<PublishedLegalEdition?> FindPublishedEditionAsync(LegalDocumentKind kind, CancellationToken ct)
        => _db.LegalDocuments
              .AsNoTracking()
              .Where(d => d.Kind == kind && d.Status == LegalDocumentStatus.Published)
              .Select(d => new PublishedLegalEdition(d.Id.Value, d.Version.Value, d.EffectiveFrom!.Value))
              .FirstOrDefaultAsync(ct);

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
        catch (DbUpdateException ex) when (LegalUniqueViolation(ex) is { } constraint)
        {
            throw new InvalidOperationException(DomainErrorFor(constraint), ex);
        }
    }

    /// <summary>
    /// The constraint name of a 23505 raised by a LEGAL-DOCUMENT index, or null for anything else.
    /// </summary>
    /// <remarks>
    /// The prefix test is the load-bearing part. This context also maps <c>PlatformContentPage</c>, and
    /// both repositories are handed the SAME scoped instance — so a save issued from a legal handler
    /// flushes a content page's pending slug change too. Without the prefix, that page's
    /// <c>uq_platform_content_pages_actor_slug</c> collision would be reported to a legal-document
    /// author as «somebody else just changed this document», which is the wrong aggregate and the wrong
    /// advice. Another aggregate's conflict belongs to that aggregate's caller, untranslated.
    /// </remarks>
    private static string? LegalUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg
        && pg.ConstraintName?.StartsWith("uq_legal_", StringComparison.Ordinal) == true
            ? pg.ConstraintName
            : null;

    // A legal index this method does not know by name is still a conflict a human caused, so it gets a
    // refusal rather than falling through to the raw exception — the alternative is that adding an index
    // later silently reopens the hole this method exists to close. It is also the one branch that can
    // dress a deterministic defect as a transient one, so it is the one branch that logs: an unmapped
    // 23505 must be observable to us without changing what the author is shown.
    private string DomainErrorFor(string constraintName)
    {
        switch (constraintName)
        {
            case "uq_legal_documents_kind_published": return DomainErrorCodes.Legal.ConcurrentPublish;
            case "uq_legal_documents_kind_announced": return DomainErrorCodes.Legal.AnnouncementPending;
            case "uq_legal_documents_kind_version": return DomainErrorCodes.Legal.DraftAlreadyExists;
            case "uq_legal_document_translations_document_locale": return DomainErrorCodes.Legal.TranslationConflict;
            default:
                _logger?.LogWarning(
                    "Unmapped unique violation on {Constraint} reported to the author as {Code}. If this "
                    + "recurs it is a defect, not a lost race — retrying will never clear it.",
                    constraintName, DomainErrorCodes.Legal.ConcurrentChange);
                return DomainErrorCodes.Legal.ConcurrentChange;
        }
    }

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
