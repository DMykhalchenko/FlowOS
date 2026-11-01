// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;

namespace FlowOS.Modules.Practitioner.Domain.Invitations;

// D23-L3 / D23-K6 — the token IS the invitation: it travels alone inside an SMS or a link the host copies,
// and it is presented by a person who is not signed in yet. 256 bits of cryptographic randomness, not a
// Guid: unique is a different property from unguessable, and this value is a stranger's way onto a
// studio's roster. Its own type rather than CRM's InvitationToken because Practitioner cannot reference CRM.
public readonly record struct InstructorInvitationToken(string Value)
{
    private const int Bytes = 32;

    public static InstructorInvitationToken New()
        => new(Convert.ToBase64String(RandomNumberGenerator.GetBytes(Bytes))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_'));

    public override string ToString() => Value;
}
