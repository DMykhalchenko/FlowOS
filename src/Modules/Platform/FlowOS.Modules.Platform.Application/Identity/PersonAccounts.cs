// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Audit;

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
    bool HasPassword);

public sealed record PersonLookupResult(
    PlatformAdminLookupKind Kind,
    IReadOnlyList<PersonAccount> Accounts,
    int TotalMatches)
{
    public bool Truncated => TotalMatches > Accounts.Count;
}

/// <summary>A phone number held by more than one account. <see cref="PhoneMasked"/> groups by the FULL value.</summary>
public sealed record DuplicatePhone(string PhoneMasked, IReadOnlyList<PersonAccount> Accounts);
