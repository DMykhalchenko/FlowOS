// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.ContentHub;

public interface ILegalDocumentAdminClient
{
    Task<IReadOnlyList<LegalDocumentVersionDto>> GetVersionsAsync(LegalDocumentKind kind, CancellationToken ct);
    Task<LegalDocumentVersionDto?> GetVersionAsync(Guid id, CancellationToken ct);
    Task<LegalDocumentVersionDto> DraftAsync(LegalDocumentKind kind, CancellationToken ct);
    Task<LegalDocumentVersionDto> SetTranslationAsync(Guid id, string locale, string title, string bodyMarkdown, string? changeSummary, CancellationToken ct);
    // `effectiveFrom` null publishes at once; a date at least 14 days ahead announces the version (DEC-304 item 3, #7558).
    Task<LegalDocumentVersionDto> PublishAsync(Guid id, OperatorContext @operator, string reason, DateTimeOffset? effectiveFrom, CancellationToken ct);
}

// Each operation resolves its handler from a fresh DI child scope rather than constructor-injecting
// them, so a read from the list page and a write from the editor never share (and race on) the one
// circuit-scoped DbContext (#2453). See ADR-0014, StudioSettingsClient, PlatformContentAdminClient.
public sealed class LegalDocumentAdminClient : ILegalDocumentAdminClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public LegalDocumentAdminClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<LegalDocumentVersionDto>> GetVersionsAsync(LegalDocumentKind kind, CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetLegalDocumentVersionsQueryHandler>();
        return await handler.HandleAsync(new GetLegalDocumentVersionsQuery(kind), ct).ConfigureAwait(false);
    }

    // The editor addresses one version by id, and there is no single-version query: the list query is
    // the read, and the id selects from it. A second query would be a second definition of what an
    // author may see, over the same rows.
    public async Task<LegalDocumentVersionDto?> GetVersionAsync(Guid id, CancellationToken ct)
    {
        foreach (var kind in Enum.GetValues<LegalDocumentKind>())
        {
            var versions = await GetVersionsAsync(kind, ct).ConfigureAwait(false);
            var match = versions.FirstOrDefault(v => v.Id == id);
            if (match is not null)
                return match;
        }

        return null;
    }

    public async Task<LegalDocumentVersionDto> DraftAsync(LegalDocumentKind kind, CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<DraftLegalDocumentVersionHandler>();
        return await handler.HandleAsync(new DraftLegalDocumentVersionCommand(kind), ct).ConfigureAwait(false);
    }

    public async Task<LegalDocumentVersionDto> SetTranslationAsync(
        Guid id, string locale, string title, string bodyMarkdown, string? changeSummary, CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetLegalDocumentTranslationHandler>();
        return await handler.HandleAsync(
            new SetLegalDocumentTranslationCommand(new LegalDocumentId(id), locale, title, bodyMarkdown, changeSummary),
            ct).ConfigureAwait(false);
    }

    public async Task<LegalDocumentVersionDto> PublishAsync(Guid id, OperatorContext @operator, string reason, DateTimeOffset? effectiveFrom, CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<PublishLegalDocumentHandler>();
        return await handler.HandleAsync(new PublishLegalDocumentCommand(new LegalDocumentId(id), @operator, reason, effectiveFrom), ct).ConfigureAwait(false);
    }
}
