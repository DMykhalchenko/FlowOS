// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;

namespace FlowOS.Modules.Booking.Application.Commands;

// #9046 layer 3 — the personal link token of a guest's booking: 32 random bytes, shown once as base64url, kept only as
// its SHA-256. A token is a bearer secret that cancels the booking, so it is never derivable from anything the page
// shows, and a database read yields no working link.
public static class BookingPersonalLink
{
    public const int TokenBytes = 32;

    public static string NewToken() => Base64Url(RandomNumberGenerator.GetBytes(TokenBytes));

    public static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
