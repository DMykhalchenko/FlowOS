// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Application.Commands;

/// <summary>Writes one locale's text into a draft version. Adds it, or replaces it if already present.</summary>
public sealed record SetLegalDocumentTranslationCommand(
    LegalDocumentId Id,
    string Locale,
    string Title,
    string BodyMarkdown,
    string? ChangeSummary = null);

public sealed class SetLegalDocumentTranslationHandler
{
    private readonly ILegalDocumentRepository _repository;

    private readonly TimeProvider _clock;

    public SetLegalDocumentTranslationHandler(ILegalDocumentRepository repository, TimeProvider clock)
    {
        _repository = repository;
        _clock = clock;
    }

    public async Task<LegalDocumentVersionDto> HandleAsync(
        SetLegalDocumentTranslationCommand command, CancellationToken ct)
    {
        var document = await _repository.FindByIdAsync(command.Id, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException("legal.not_found");

        // The draft-only rule is the aggregate's (SetTranslation calls EnsureDraft), and it stays there:
        // re-checking the status here would be a second copy of an invariant that already has an owner.
        document.SetTranslation(
            LocaleCode.Create(command.Locale),
            command.Title,
            new LegalBody(command.BodyMarkdown),
            _clock.GetUtcNow(),
            command.ChangeSummary);

        await _repository.SaveChangesAsync(ct).ConfigureAwait(false);

        return LegalDocumentVersionDto.From(document);
    }
}
