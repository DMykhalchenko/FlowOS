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

    public async Task AddAsync(LegalDocument document, CancellationToken ct)
        => await _db.LegalDocuments.AddAsync(document, ct).ConfigureAwait(false);

    public Task SaveChangesAsync(CancellationToken ct) => _db.SaveChangesAsync(ct);
}
