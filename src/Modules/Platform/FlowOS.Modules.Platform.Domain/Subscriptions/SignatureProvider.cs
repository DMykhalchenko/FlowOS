// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

/// <summary>
/// The qualified-signature instruments this feature accepts (owner ruling, 2026-08-26/2026-08-27,
/// #4507). Deliberately closed to these two — BankID НБУ is identification only (low trust level in the
/// national scheme, not a signing instrument) and commercial qualified providers (Вчасно.КЕП,
/// DepositSign) are out of scope. The exclusion is structural: there is no member to bypass.
/// </summary>
/// <remarks>
/// Persisted as a STRING, not an ordinal int. BankID has been flagged by the owner as a possible future
/// *identification* addition, which would make this a 2→3 member set — string persistence sidesteps the
/// append-only-ordinal constraint entirely.
/// </remarks>
public enum SignatureProvider
{
    /// <summary>Дія.Підпис — the phone-based qualified signature.</summary>
    DiiaSignature,

    /// <summary>A file-based КЕП (.dat/.jks/.pfx) from any accredited ЦСК, including banks' and Дія's own.</summary>
    FileKey,
}
