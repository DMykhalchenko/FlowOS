// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Booking;

/// <summary>
/// DEC-281 / D28-B3 — what a guest agrees to by booking: the PUBLISHED versions of the platform terms and of the privacy policy, with the time and the door. Lives in the composition root
/// because it is the only layer that sees both ContentHub (the documents) and Booking (the record), which do not reference each other (same shape as <c>AcceptedTermsResolver</c>).
/// Answers null when either document has no published edition: nothing is in force to be accepted, and a record naming a version that does not exist would be a false claim.
/// </summary>
public interface IPlatformConsentResolver
{
    Task<ConsentRecord?> ResolveAsync(ConsentChannel channel, DateTimeOffset nowUtc, CancellationToken cancellationToken);
}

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
