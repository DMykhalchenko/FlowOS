// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Privacy;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Web.LiveSignals;

// The account a notification's recipient is, for the handlers that tell that person's open screens. An ACTOR ref is the person; a CLIENT ref is a studio's row for a person and is resolved to the account behind it —
// a client with no account has no screen open, so there is nobody to tell.
internal static class RecipientActors
{
    public static async Task<PlatformActorId?> ResolveAsync(
        IPersonalDataSubjectResolver subjects, RecipientRef recipient, TenantId? tenant, CancellationToken cancellationToken)
    {
        if (recipient.IsActor)
            return new PlatformActorId(recipient.Id);

        // A client ref is tenant-scoped: without the tenant the question has no answer, and guessing one would resolve the wrong person.
        return tenant is { } studio
            ? await subjects.ResolveClientAsync(studio, recipient.Id, cancellationToken).ConfigureAwait(false)
            : null;
    }
}
