using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Application.Queries;

public interface ILegalDocumentRepository
{
    /// <summary>The single currently-published version of a kind, or null if none has been published.</summary>
    Task<LegalDocument?> FindPublishedAsync(LegalDocumentKind kind, CancellationToken ct);

    /// <summary>
    /// A specific version, whatever its status. Exists so a consent record can resolve the exact text
    /// that was accepted, including after it has been superseded.
    /// </summary>
    Task<LegalDocument?> FindAsync(LegalDocumentKind kind, DocumentVersion version, CancellationToken ct);

    Task AddAsync(LegalDocument document, CancellationToken ct);

    Task SaveChangesAsync(CancellationToken ct);
}
