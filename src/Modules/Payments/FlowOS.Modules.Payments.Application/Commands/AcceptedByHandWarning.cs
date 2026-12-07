// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.Aggregates;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Application.Commands;

// #12365 — a `reversed` for a checkout the host accepted by hand: it returns the provider's money, never the hand receipt, so nothing is written and this line is its trace.
internal static class AcceptedByHandWarning
{
    public static void Log(ILogger logger, Payment payment, string status, string providerRef) =>
        logger.LogError(
            "Provider reported {Status} for {ProviderRef}, but payment {PaymentId} (order {OrderId}, tenant {TenantId}, {AmountKopecks} kopecks) was accepted by hand ({AcceptedMethod}); the row is left as it is.",
            status, providerRef, payment.Id, payment.OrderId, payment.TenantId.Value, payment.AmountKopecks, payment.AcceptedMethod);
}
