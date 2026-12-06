// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// D52-X66b (2) — a teacher's NEW class that can only be paid online is not created once the month's online payments are used up. Only a
// practitioner-owned class carries its own payment Timing: a studio's class takes the studio's policy (DEC-250 K3), which is not this gate's to read.
// A class that already has the terms is never asked again, so editing a published prepay class stays possible.
internal static class NewPrepayClassCheck
{
    internal static async Task EnsureAllowedAsync(
        INewPrepayClassGate? gate, PlatformActorId? practitioner, PaymentTerms terms, CancellationToken cancellationToken)
    {
        if (gate is null || practitioner is not { } actor || terms.Timing != PaymentTiming.Prepay)
            return;

        if (await gate.IsClosedAsync(actor, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Platform.QuotaExceededPrepayClass);
    }
}
