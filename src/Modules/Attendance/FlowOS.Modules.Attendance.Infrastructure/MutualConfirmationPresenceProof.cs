// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Infrastructure;

// DEC-043 Ratified: mutual-confirmation strategy. Proof: Host anchor + at least one
// distinct other present participant. "Mutual" means the host cannot be the only
// occupant — the act requires another real person to confirm the event happened.
public sealed class MutualConfirmationPresenceProof : IPresenceProof
{
    public PresenceProofResult TryAssemble(ActOccurrence occurrence)
    {
        var missing = new List<ActRole>();

        var presentParts = occurrence.Parts
            .Where(p => p.Fulfilment == PartFulfilment.Present && p.Subject.HasValue)
            .ToList();

        var hostPresent = presentParts.Any(p => p.Role == ActRole.Host);
        var othersPresent = presentParts.Any(p => p.Role != ActRole.Host);

        if (!hostPresent) missing.Add(ActRole.Host);
        if (!othersPresent) missing.Add(ActRole.Student);

        return missing.Count == 0
            ? new PresenceProofResult.Assembled()
            : new PresenceProofResult.NotFulfilled(missing.AsReadOnly());
    }
}
