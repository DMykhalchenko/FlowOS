// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;

namespace FlowOS.Modules.Platform.Domain.Privacy;

/// <summary>
/// The one-time-ish link a data-export package is handed over through: a bearer token, a window it is
/// good for, and a budget of uses.
/// </summary>
/// <remarks>
/// <para>Possession of the token IS the claim — it guards a complete personal dossier assembled across
/// every tenant the actor takes part in, which makes it a credential and not an identifier. Hence the
/// two limits below, and hence the fixed-time comparison in <see cref="Matches"/>.</para>
///
/// <para><b>The two constants are owner rulings (#4539), not tuning.</b> Seven days sits well inside the
/// thirty the public copy promises, leaving room for a second attempt; five uses covers a re-download
/// from another device or after a broken transfer without the link behaving like a permanent URL. They
/// live here rather than in configuration on purpose: changing a compliance-relevant window should be a
/// reviewed diff, not a deployment variable.</para>
///
/// <para>The token is supplied by the caller, never generated here — the same contract as
/// <c>TelegramLinkCode.Issue</c>. A domain type that reached for a random source would be untestable at
/// exactly the boundaries that matter, and secret generation belongs where the crypto provider is.</para>
/// </remarks>
public readonly record struct DataExportDeliveryLink(
    string Token,
    DateTimeOffset ExpiresAtUtc,
    int MaxUses,
    int UseCount,
    DateTimeOffset? LastUsedAtUtc)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);
    public const int UseBudget = 5;

    public static DataExportDeliveryLink Issue(string token, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(token))
            throw new InvalidOperationException("privacy.export_link_token_required");

        return new DataExportDeliveryLink(token, now.Add(Lifetime), UseBudget, UseCount: 0, LastUsedAtUtc: null);
    }

    public bool IsExpired(DateTimeOffset now) => now > ExpiresAtUtc;

    /// <summary>Is this a credential at all — as opposed to a value that merely type-checks?</summary>
    /// <remarks>
    /// This type is a record struct with a public primary constructor, so <c>default</c> and any
    /// hand-assembled value bypass <see cref="Issue"/> and compile. A default one has a null token, an
    /// expiry at <c>DateTimeOffset.MinValue</c> and a budget of zero, so it is born unusable — which is
    /// harmless only if somebody asks. <see cref="DataExportPackage.Build"/> is who asks.
    /// </remarks>
    public bool IsUsable(DateTimeOffset now) =>
        !string.IsNullOrWhiteSpace(Token) && MaxUses > 0 && !IsExpired(now) && !IsExhausted;

    public bool IsExhausted => UseCount >= MaxUses;

    // Ordinal equality would answer this correctly and leak how much of the token a guess got right.
    // The comparison is on the caller's path for a credential, so it runs in fixed time.
    // Token is guarded as well as candidate: a struct reaching here as `default`, or materialised from a
    // column that is not yet non-nullable (the mapping lands in #4617), would otherwise throw out of a
    // comparison — and the download endpoint would answer a 500 carrying a non-domain exception where the
    // whole point is a flat 404.
    public bool Matches(string candidate) =>
        !string.IsNullOrEmpty(candidate)
        && !string.IsNullOrEmpty(Token)
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(Token), Encoding.UTF8.GetBytes(candidate));

    /// <summary>Spend one use, returning the link as it now stands.</summary>
    /// <remarks>
    /// Refuses rather than saturating: a caller that ignored <see cref="IsExpired"/> or
    /// <see cref="IsExhausted"/> and got a link back unchanged would serve the bytes and believe it had
    /// been allowed to.
    /// </remarks>
    public DataExportDeliveryLink Consume(DateTimeOffset now)
    {
        if (IsExpired(now))
            throw new InvalidOperationException("privacy.export_link_expired");

        if (IsExhausted)
            throw new InvalidOperationException("privacy.export_link_exhausted");

        return this with { UseCount = UseCount + 1, LastUsedAtUtc = now };
    }
}
