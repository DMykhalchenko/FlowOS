// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Domain.Events;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Application.Conversion;
using FlowOS.Modules.Platform.Application.Feedback;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Domain.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #5971 — every operator action now takes the audit trail as a constructor dependency, and two outbox
/// handlers exist only in the composition root. Neither is visible to a unit test: a handler whose new
/// dependency was never registered builds fine, compiles fine, and throws on the first real click — and
/// nothing in this suite drove <c>/admin/tenants</c> or <c>/admin/practitioners</c> at all. Resolving them from
/// the REAL <c>Program</c> is what shows the wiring holds.
/// </summary>
public sealed class OperatorAuditCompositionTests
{
    [Fact]
    public async Task EveryAuditedOperatorHandler_ResolvesFromTheRealCompositionRoot()
    {
        await using var factory = new BadgeWebFactory(HealthStatus.Healthy);
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;

        Type[] handlers =
        [
            typeof(OperatorAuditTrail),
            typeof(ListOperatorAuditEntriesHandler),
            typeof(PurgeExpiredOperatorAuditEntriesHandler),
            typeof(SuspendTenantHandler),
            typeof(ActivateTenantHandler),
            typeof(DeactivateTenantHandler),
            typeof(ResolvePrivacyRequestHandler),
            typeof(ResolveConversionLeadHandler),
            typeof(StartFeedbackSubmissionHandler),
            typeof(ResolveFeedbackSubmissionHandler),
            typeof(LinkFeedbackSubmissionIssueHandler),
            typeof(GrantSubscriptionDiscountHandler),
            typeof(RemoveSubscriptionDiscountHandler),
            typeof(IssueSubscriptionInvoiceHandler),
            typeof(ConfirmSubscriptionInvoiceSettlementHandler),
            typeof(PublishLegalDocumentHandler),
            typeof(SuspendPractitionerProfileHandler),
        ];

        foreach (var handler in handlers)
            Assert.NotNull(services.GetRequiredService(handler));
    }

    [Fact]
    public async Task TheCrossModuleBridgeHandlers_AreRegisteredWithTheOutbox_ForTheirEvents()
    {
        await using var factory = new BadgeWebFactory(HealthStatus.Healthy);
        using var scope = factory.Services.CreateScope();

        var registered = scope.ServiceProvider.GetServices<IOutboxEventHandler>().Select(h => h.EventType).ToHashSet();

        Assert.Contains(typeof(LegalDocumentPublished).FullName!, registered);
        Assert.Contains(typeof(PractitionerProfileSuspended).FullName!, registered);
    }
}
