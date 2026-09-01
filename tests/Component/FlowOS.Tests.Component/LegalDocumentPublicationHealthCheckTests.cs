// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Web.Legal;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// #4915 — a missing required legal instrument used to be observable only through one swallowed-exception
/// log line in <see cref="LegalDocumentSeeder"/>. This check is the loud signal instead: it must read
/// Unhealthy in exactly the state that blocks every subscription purchase.
/// </summary>
public sealed class LegalDocumentPublicationHealthCheckTests
{
    [Fact]
    public async Task IsHealthyWhenEveryRequiredInstrumentIsPublished()
    {
        var resolver = new FakeResolver(
            AcceptedLegalDocument.Create(AcceptedLegalDocumentKind.PublicOffer, Guid.NewGuid(), 1, DateTimeOffset.UtcNow),
            AcceptedLegalDocument.Create(AcceptedLegalDocumentKind.RefundPolicy, Guid.NewGuid(), 1, DateTimeOffset.UtcNow));

        var result = await new LegalDocumentPublicationHealthCheck(resolver)
            .CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    // The exact scenario #4915 reports: LegalDocumentSeeder failed silently, nothing is published, and
    // StartSubscriptionPurchaseHandler now refuses every purchase — this must be visible without logs.
    [Fact]
    public async Task IsUnhealthyWhenNoRequiredInstrumentIsPublished()
    {
        var resolver = new FakeResolver();

        var result = await new LegalDocumentPublicationHealthCheck(resolver)
            .CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Contains("PublicOffer", result.Description);
        Assert.Contains("RefundPolicy", result.Description);
    }

    [Fact]
    public async Task IsUnhealthyWhenOnlyOneRequiredInstrumentIsMissing()
    {
        var resolver = new FakeResolver(
            AcceptedLegalDocument.Create(AcceptedLegalDocumentKind.PublicOffer, Guid.NewGuid(), 1, DateTimeOffset.UtcNow));

        var result = await new LegalDocumentPublicationHealthCheck(resolver)
            .CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Contains("RefundPolicy", result.Description);
        Assert.DoesNotContain("PublicOffer,", result.Description);
    }

    private sealed class FakeResolver(params AcceptedLegalDocument[] published) : IAcceptedTermsResolver
    {
        public Task<IReadOnlyList<AcceptedLegalDocument>> ResolveInForceAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AcceptedLegalDocument>>(published);
    }
}
