// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Web.Payments;

// #4638-shaped (AGENTS.md: PaymentClientId is a discriminated (Kind, Guid), never a bare CRM guid): the payer of a booking is ordinarily
// a CRM client, but a platform actor (someone with no studio-local CRM row) is a legitimate payer too, and the two need different
// RecipientRef kinds. One place, for every message addressed to a payer (the automatic checkout reminders, the host's manual one).
internal static class PaymentPayerRecipient
{
    public static string? Of(PaymentClientId clientId) =>
        clientId.AsCrmClientId is { } crmClientId ? RecipientRef.ForClient(crmClientId).ToString()
        : clientId.AsPlatformActorId is { } actorId ? RecipientRef.ForActor(actorId.Value).ToString()
        : null;
}
