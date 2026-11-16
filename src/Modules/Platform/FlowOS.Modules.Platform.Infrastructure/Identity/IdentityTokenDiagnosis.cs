// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Platform.Infrastructure.Identity;

public enum IdentityTokenFate
{
    Usable = 0,
    Expired = 1,
    Used = 2,
    Unreadable = 3,
}

// DEC-292 item 6 / D32-K9 (#7531). Identity's data-protection token answers «invalid token» for an expired link and
// for a used one alike, so «Посилання застаріло» could not name the reason. The token already carries what tells
// them apart — its creation time and the user's security stamp at issue — and Identity changes the stamp when a
// password is reset, so a stamp that no longer matches means the token was spent (or superseded by a later change).
// This reads those two facts back; it never accepts a token, ResetPasswordAsync / ConfirmEmailAsync still do.
//
// The layout mirrors DataProtectorTokenProvider: Int64 UTC ticks, user id, purpose, then the stamp when the store keeps one,
// protected under the purpose Identity names its provider by. If a framework upgrade changes it, the token reads as
// Unreadable and the page falls back to the combined reason — never to a wrong claim.
public sealed class IdentityTokenDiagnosis(
    IDataProtectionProvider dataProtection,
    IOptions<DataProtectionTokenProviderOptions> options,
    TimeProvider clock)
{
    public IdentityTokenFate Diagnose(FlowOSUser user, string purpose, string token)
    {
        if (!TryRead(token, out var issuedAt, out var userId, out var tokenPurpose, out var stamp) ||
            userId != user.Id.ToString() ||
            tokenPurpose != purpose)
            return IdentityTokenFate.Unreadable;

        if (clock.GetUtcNow() - issuedAt > options.Value.TokenLifespan)
            return IdentityTokenFate.Expired;

        return stamp is not null && stamp != user.SecurityStamp
            ? IdentityTokenFate.Used
            : IdentityTokenFate.Usable;
    }

    private bool TryRead(string token, out DateTimeOffset issuedAt, out string userId, out string purpose, out string? stamp)
    {
        issuedAt = default;
        userId = purpose = string.Empty;
        stamp = null;
        try
        {
            var protector = dataProtection.CreateProtector(options.Value.Name ?? "DataProtectorTokenProvider");
            using var stream = new MemoryStream(protector.Unprotect(Convert.FromBase64String(token)));
            using var reader = new BinaryReader(stream);
            issuedAt = new DateTimeOffset(reader.ReadInt64(), TimeSpan.Zero);
            userId = reader.ReadString();
            purpose = reader.ReadString();
            stamp = stream.Position < stream.Length ? reader.ReadString() : null;
            return true;
        }
        catch (Exception e) when (e is FormatException or System.Security.Cryptography.CryptographicException
                                       or EndOfStreamException or ArgumentException)
        {
            return false;
        }
    }
}
