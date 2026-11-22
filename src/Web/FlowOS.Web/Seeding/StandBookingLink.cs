// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;

namespace FlowOS.Web.Seeding;

// FlowOS#11048 (D9) — the personal link of a booking (`/b/{token}`) is a bearer secret: random, shown once, kept only as its hash, so nothing could know it in advance, and the help article «Як оплатити за посиланням»
// walks that page. On a STAND the token of one seeded booking is instead derived from the stand secret — the secret that already lets its holder sign in as any account on the stand — so the capture run computes
// the same value without the database or the chat ever carrying it. It is used only where VerificationStand carries a secret of the minimum length (never Production: the stand switch is refused there), and only for
// the booking a scenario names; a token minted by the product stays random.
public static class StandBookingLink
{
    // The same alphabet and length as BookingPersonalLink.NewToken (32 bytes, base64url without padding), so the page and the hash read it like any other.
    public static string Token(string standSecret, string label)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(standSecret);
        ArgumentException.ThrowIfNullOrWhiteSpace(label);

        var bytes = HMACSHA256.HashData(Encoding.UTF8.GetBytes(standSecret), Encoding.UTF8.GetBytes($"stand-booking-link|{label}"));
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
