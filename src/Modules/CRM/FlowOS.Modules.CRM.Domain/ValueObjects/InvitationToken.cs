// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;

namespace FlowOS.Modules.CRM.Domain.ValueObjects;

// #2168 — the token IS the invitation. It travels alone, in a link, through a channel the platform does not
// control (Telegram, a text message, a scrap of paper), and it arrives at an endpoint where nobody is signed
// in yet. So the person holding it is, at that moment, anonymous: the token is the only credential, and it is
// looked up across tenants because the tenant is not known until the token resolves.
//
// That is why it is 256 bits of cryptographic randomness and not a Guid: a Guid is unique, which is a
// different property from unguessable, and this value guards a stranger's path into a studio's client record.
public readonly record struct InvitationToken(string Value)
{
    private const int Bytes = 32;

    public static InvitationToken New()
        => new(Base64UrlEncode(RandomNumberGenerator.GetBytes(Bytes)));

    // URL-safe: this value's whole life is spent inside a link someone pastes into a chat.
    private static string Base64UrlEncode(byte[] bytes)
        => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public override string ToString() => Value;
}
