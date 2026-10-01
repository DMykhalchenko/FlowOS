// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Seeding;

/// <summary>
/// #5135 — the account key is a phone number, so every seeded account needs one, and it must be
/// UNIQUE: the key's uniqueness is Identity's unique index on NormalizedUserName, which a duplicate
/// would trip at seed time rather than at review time.
///
/// Derived from the seed's own email so it is deterministic — the same scenario re-seeded produces
/// the same account rather than a second one — and issued under country code +999, which is
/// unassigned in E.164. That is the point: a seeded number cannot collide with a real person's, and
/// cannot be mistaken for one in a bug report.
/// </summary>
public static class SeedPhones
{
    private const string SyntheticCountryCode = "999";

    internal const string SyntheticPrefix = "+" + SyntheticCountryCode;

    // A seed may confirm only a number it invented — the guard (PhoneIdentityWritesAskTheConflictLookupTests)
    // reads "SeedPhones." in a confirmation write as the proof of that, so confirm through this check.
    public static bool IsSynthetic(string? phoneNumber) =>
        phoneNumber is not null && phoneNumber.StartsWith(SyntheticPrefix, StringComparison.Ordinal);

    public static AccountPhoneKey For(string seedEmail)
    {
        if (string.IsNullOrWhiteSpace(seedEmail))
            throw new InvalidOperationException("seed.phone_source_required");

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(seedEmail.Trim().ToLowerInvariant()));

        // Nine digits from the first four bytes: enough range that a collision across the seed set is
        // not a practical concern, and a fixed length so every seeded key has the same shape.
        var national = (BitConverter.ToUInt32(hash, 0) % 1_000_000_000U).ToString("D9");

        return AccountPhoneKey.Create($"+{SyntheticCountryCode}{national}");
    }
}
