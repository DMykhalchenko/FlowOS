// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;

namespace FlowOS.Modules.Telegram.Application.Commands;

// Shared by the personal deep-link and group-link code issuers (#4527, caught in review — the
// group-link version had copy-pasted this verbatim): both mint a one-time Telegram deep-link/start-
// payload code and need the identical credential strength and encoding.
// (Deliberately not spelling out the two handler class names here — OrphanedHandlerGuardTests treats
// any text mention as a "caller", and the group-link one is a documented, not-yet-wired orphan.)
internal static class TelegramCredentialCode
{
    private const int CodeBytes = 32;

    // A CREDENTIAL — whoever holds it can act as whatever it proves — so it is drawn from a cryptographic
    // RNG, not Guid.NewGuid() and certainly not Random. Telegram's start payload allows [A-Za-z0-9_-] and
    // at most 64 characters; 32 bytes of randomness in base64url is 43, comfortably inside that and far
    // beyond guessing.
    public static string Generate() => Base64Url(RandomNumberGenerator.GetBytes(CodeBytes));

    // Telegram's payload alphabet — '+', '/' and '=' are not in it, so a plain Base64 string would be
    // silently mangled by the link rather than rejected, and the code would simply never match.
    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    // A code a PERSON TYPES BY HAND (#4514), unlike Generate() above which only ever travels inside a
    // deep link URL. Short, and drawn from an alphabet with the visually-confusable characters removed
    // (0/O, 1/I/L) so a person copying it off a phone screen doesn't retype the wrong glyph. Still drawn
    // from a cryptographic RNG — it is a credential exactly as much as the long form is, just a shorter
    // one traded against a shorter lifetime (TelegramLinkCode.Lifetime, 15 minutes) and single use.
    private const string ShortAlphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";
    private const int ShortCodeLength = 8;

    public static string GenerateShort() => RandomNumberGenerator.GetString(ShortAlphabet, ShortCodeLength);
}
