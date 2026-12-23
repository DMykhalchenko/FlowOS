// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Application.Commands;

/// <summary>Opens the next version of a legal instrument for authoring.</summary>
public sealed record DraftLegalDocumentVersionCommand(LegalDocumentKind Kind);

public sealed class DraftLegalDocumentVersionHandler
{
    private readonly ILegalDocumentRepository _repository;

    private readonly TimeProvider _clock;

    public DraftLegalDocumentVersionHandler(ILegalDocumentRepository repository, TimeProvider clock)
    {
        _repository = repository;
        _clock = clock;
    }

    public async Task<LegalDocumentVersionDto> HandleAsync(
        DraftLegalDocumentVersionCommand command, CancellationToken ct)
    {
        // At most one draft per kind, refused here rather than left to the (Kind, Version) unique index.
        // The index would also stop it, as a 23505 the caller cannot act on — and worse, only sometimes:
        // two drafts opened against DIFFERENT published versions would carry different version numbers
        // and both persist, leaving the author two half-written policies and no rule about which wins.
        var existing = await _repository.FindDraftAsync(command.Kind, ct).ConfigureAwait(false);
        if (existing is not null)
            throw new InvalidOperationException("legal.draft_already_exists");

        // The next number follows the newest version that exists, announced or in force: a draft opened while a version waits for its date must not reuse its number.
        var announced = await _repository.FindAnnouncedAsync(command.Kind, ct).ConfigureAwait(false);
        var current = announced ?? await _repository.FindPublishedAsync(command.Kind, ct).ConfigureAwait(false);
        var version = current is null ? DocumentVersion.Initial : current.Version.Next();

        var document = LegalDocument.Draft(command.Kind, version, _clock.GetUtcNow());

        await _repository.AddAsync(document, ct).ConfigureAwait(false);
        await _repository.SaveChangesAsync(ct).ConfigureAwait(false);

        return LegalDocumentVersionDto.From(document);
    }
}
