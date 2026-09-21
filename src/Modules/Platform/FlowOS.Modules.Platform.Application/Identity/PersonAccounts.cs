// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Modules.Platform.Application.Identity;

public enum AccountKeyShape
{
    Email,
    Phone,
    Other,
}

/// <summary>
/// One account, as a platform operator sees it (#5879). The phone is carried MASKED — the unmasked value
/// never leaves the reader, so a page cannot leak it by forgetting to mask. The email is shown in full: an
/// operator already sees it on the privacy queue.
/// </summary>
public sealed record PersonAccount(
    Guid AccountId,
    AccountKeyShape KeyShape,
    string? Email,
    string? PhoneMasked,
    bool PhoneConfirmed,
    bool HasPassword,
    AccountLockKind? OperatorLockKind = null,
    string? OperatorLockReason = null,
    string? InternalReason = null,
    bool EmailConfirmed = false)
{
    // #5976 — state, not fact: the row shows these as pills (users/spec.md → Account controls), never in the
    // fact line. The reason is operator-only on this surface, including for a Compromise lock.
    public bool IsOperatorLocked => OperatorLockKind is not null;

    public bool IsInternal => InternalReason is not null;
}

public sealed record PersonLookupResult(
    PlatformAdminLookupKind Kind,
    IReadOnlyList<PersonAccount> Accounts,
    int TotalMatches)
{
    public bool Truncated => TotalMatches > Accounts.Count;
}

/// <summary>A phone number held by more than one account. <see cref="PhoneMasked"/> groups by the FULL value.</summary>
public sealed record DuplicatePhone(string PhoneMasked, IReadOnlyList<PersonAccount> Accounts);
