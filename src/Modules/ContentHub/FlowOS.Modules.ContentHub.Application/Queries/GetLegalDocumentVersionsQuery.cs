// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Domain.Aggregates;

namespace FlowOS.Modules.ContentHub.Application.Queries;

/// <summary>Every version of one legal instrument, newest first — the authoring list.</summary>
public sealed record GetLegalDocumentVersionsQuery(LegalDocumentKind Kind);

public sealed class GetLegalDocumentVersionsQueryHandler
{
    private readonly ILegalDocumentRepository _repository;

    public GetLegalDocumentVersionsQueryHandler(ILegalDocumentRepository repository) => _repository = repository;

    /// <summary>
    /// Superseded versions are returned, not filtered out. They are the reason the aggregate versions at
    /// all: a consent record points at the version accepted, and hiding it from the only surface that
    /// lists versions would make "what did this person agree to" unanswerable from the product.
    /// </summary>
    public async Task<IReadOnlyList<LegalDocumentVersionDto>> HandleAsync(
        GetLegalDocumentVersionsQuery query, CancellationToken ct)
    {
        var documents = await _repository.ListAsync(query.Kind, ct).ConfigureAwait(false);
        return [.. documents.Select(LegalDocumentVersionDto.From)];
    }
}
