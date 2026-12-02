// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Web.Localization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.ContentHub;

public interface IPublicLegalDocumentClient
{
    // `version` opens the announced version by its number before its date (#7558); null, or any other number, serves the version in force.
    Task<PublicLegalDocumentDto?> GetPublishedAsync(LegalDocumentKind kind, string locale, CancellationToken ct, int? version = null);
}

// Resolves its handler from a fresh DI child scope instead of constructor-injecting it, so
// overlapping calls from a page and its children never share (and race on) the one
// circuit-scoped DbContext — the hazard behind #2453. See ADR-0014.
public sealed class PublicLegalDocumentClient : IPublicLegalDocumentClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PublicLegalDocumentClient(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<PublicLegalDocumentDto?> GetPublishedAsync(LegalDocumentKind kind, string locale, CancellationToken ct, int? version = null)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetPublishedLegalDocumentQueryHandler>();

        // The default locale is supplied here rather than inside the handler: SupportedCultures is the
        // Web layer's to own, and a second copy in the Application layer is how the two drift apart.
        var query = new GetPublishedLegalDocumentQuery(kind, locale, SupportedCultures.Default, version);
        return await handler.HandleAsync(query, ct).ConfigureAwait(false);
    }
}
