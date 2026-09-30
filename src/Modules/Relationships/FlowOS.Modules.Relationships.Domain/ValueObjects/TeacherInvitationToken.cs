// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;

namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

// #6652 — the token IS the invitation: it travels alone in a link and is presented by someone who may not
// have an account yet, so it is the only credential. 256 bits of cryptographic randomness, not a Guid (unique
// is a different property from unguessable). Mirrors CRM's InvitationToken rather than referencing it —
// modules do not reference each other's internals.
public readonly record struct TeacherInvitationToken(string Value)
{
    private const int Bytes = 32;

    public static TeacherInvitationToken New()
        => new(Convert.ToBase64String(RandomNumberGenerator.GetBytes(Bytes)).TrimEnd('=').Replace('+', '-').Replace('/', '_'));

    public override string ToString() => Value;
}
