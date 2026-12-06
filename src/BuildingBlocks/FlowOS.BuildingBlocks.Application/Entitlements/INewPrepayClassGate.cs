// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.BuildingBlocks.Application.Entitlements;

// D52-X66b (2) / DEC-433 — once a teacher's online payments of the month are used up, a NEW class that can only be paid online is not created
// (a class that already exists keeps taking payments to the end of the month). Scheduling asks; Payments, which owns the count, answers — the same
// split IPlanQuotaQuery draws for the limits Scheduling counts itself.
//
// `true` means closed: the teacher may not create a prepay-only class now. It is always `false` while Release.Platform.ProLimits is off and for a
// teacher with Pro, so a caller never needs to know why.
public interface INewPrepayClassGate
{
    Task<bool> IsClosedAsync(PlatformActorId practitioner, CancellationToken cancellationToken);
}
