// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Domain;

// K3 domain port — answers exactly one question: did the required, distinct-subject parts assemble?
// Never asserts quality, never emits a trust delta (OPEN-K1 held; DEC-043).
// Infrastructure holds implementations; the domain holds this interface (zero infra dependency).
public interface IPresenceProof
{
    PresenceProofResult TryAssemble(ActOccurrence occurrence);
}
