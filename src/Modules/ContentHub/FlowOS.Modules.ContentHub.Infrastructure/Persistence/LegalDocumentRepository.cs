using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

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

    public Task SaveChangesAsync(CancellationToken ct) => _db.SaveChangesAsync(ct);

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
