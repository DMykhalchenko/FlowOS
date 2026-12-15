// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Tests.Integration.Attendance.Domain;

// The proof of presence the persistence tests seal with: every occurrence is assembled, so a test is about the repository and not about the proof.
internal sealed class AlwaysAssembled : IPresenceProof
{
    public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
}
