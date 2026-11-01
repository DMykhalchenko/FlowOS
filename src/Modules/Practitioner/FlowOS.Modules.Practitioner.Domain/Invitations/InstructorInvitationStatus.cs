// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.Invitations;

// Persisted by ORDINAL — append-only, every value states its number (AGENTS.md). Expiry is not a status:
// it became true while nobody was looking, so InstructorInvitation.IsExpired asks the clock instead.
public enum InstructorInvitationStatus
{
    Pending = 0,
    Accepted = 1,
    Revoked = 2,
}
