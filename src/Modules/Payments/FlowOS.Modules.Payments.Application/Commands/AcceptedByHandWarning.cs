// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.Aggregates;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Application.Commands;

// #12365 — an Error, not a Warning: a `success` here is money the provider took on top of what the host accepted by hand, and until it has its own row
// this line is the only trace of it.
internal static class AcceptedByHandWarning
{
    public static void Log(ILogger logger, Payment payment, string status, string providerRef) =>
        logger.LogError(
            "Provider reported {Status} for {ProviderRef}, but payment {PaymentId} (order {OrderId}, tenant {TenantId}, {AmountKopecks} kopecks) was accepted by hand ({AcceptedMethod}); the row is left as it is. A success means the client paid twice.",
            status, providerRef, payment.Id, payment.OrderId, payment.TenantId.Value, payment.AmountKopecks, payment.AcceptedMethod);
}
