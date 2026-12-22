// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Booking;

public sealed class PlatformConsentResolver : IPlatformConsentResolver
{
    private readonly IServiceScopeFactory _scopes;

    // ADR-0014 — BookingPage injects this, which makes it circuit-scoped: the repository is resolved per call in its own scope, never shared with the page's other queries.
    public PlatformConsentResolver(IServiceScopeFactory scopes) => _scopes = scopes;

    public async Task<ConsentRecord?> ResolveAsync(ConsentChannel channel, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var documents = scope.ServiceProvider.GetRequiredService<ILegalDocumentRepository>();
        var terms = await documents.FindPublishedEditionAsync(LegalDocumentKind.TermsOfService, cancellationToken).ConfigureAwait(false);
        var policy = await documents.FindPublishedEditionAsync(LegalDocumentKind.PrivacyPolicy, cancellationToken).ConfigureAwait(false);

        return terms is null || policy is null
            ? null
            : new ConsentRecord(terms.Version, policy.Version, nowUtc, channel);
    }
}
