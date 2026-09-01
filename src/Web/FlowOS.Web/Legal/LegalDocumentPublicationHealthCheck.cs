// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Billing;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FlowOS.Web.Legal;

/// <summary>
/// #4915 — makes "no required legal instrument is published" observable at <c>/health/deep</c>, instead
/// of only as the single <see cref="LegalDocumentSeeder"/> log line that used to be the sole trace of it.
/// </summary>
/// <remarks>
/// Reads through <see cref="IAcceptedTermsResolver"/> — the SAME resolver
/// <c>StartSubscriptionPurchaseHandler</c> calls before refusing with
/// <c>platform.subscription.terms_not_published</c> — so this check goes Unhealthy exactly when a real
/// purchase would be refused, with no separate list of required kinds to drift from
/// <see cref="SubscriptionAcceptedTerms.Required"/>.
///
/// <para>Tagged "deep" only, not "ready": a missing legal instrument blocks subscription sales, not the
/// rest of the site, so it must not fail container readiness the way a database outage does (same
/// reasoning as <c>TelegramWebhookHealthCheck</c>).</para>
/// </remarks>
public sealed class LegalDocumentPublicationHealthCheck : IHealthCheck
{
    private readonly IAcceptedTermsResolver _acceptedTerms;

    public LegalDocumentPublicationHealthCheck(IAcceptedTermsResolver acceptedTerms) => _acceptedTerms = acceptedTerms;

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var accepted = await _acceptedTerms.ResolveInForceAsync(cancellationToken).ConfigureAwait(false);

        var missing = SubscriptionAcceptedTerms.Required
            .Where(kind => accepted.All(d => d.Kind != kind))
            .ToList();

        return missing.Count == 0
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy(
                $"No published edition for: {string.Join(", ", missing)}. Every subscription purchase "
                + "is refused with platform.subscription.terms_not_published.");
    }
}
