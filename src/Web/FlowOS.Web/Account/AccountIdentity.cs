// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Web.Account;

// #12190 (DEC-432, DEC-133) — what a door may say about an account: how it signs in, how it can be reached, and what it is called. The key
// (`UserName`, the `Name` claim) is none of these: since DEC-432 it may be a phone, a confirmed e-mail or `tg-<id>`, so a door that read it as a
// contact sent `tg-…` to the CRM as an e-mail, and one that read it as a name named a studio «+380…». A contact here is a CONFIRMED one or null
// (an address typed into an account and never confirmed must not bind the account to someone else's record, #11606); a name is a profile's
// display name or null, and the UI then says «Без імені» (`Account.Unnamed`), never the key. `AccountIdentityReadGuardTests` keeps the doors here.
public sealed record AccountIdentity(AccountKeyKind KeyKind, string? ConfirmedPhone, string? ConfirmedEmail, string? DisplayName)
{
    public static AccountIdentity Of(FlowOSUser user, string? displayName) => new(
        user.KeyKind,
        user is { PhoneNumberConfirmed: true } && !string.IsNullOrWhiteSpace(user.PhoneNumber) ? user.PhoneNumber : null,
        user is { EmailConfirmed: true } && !string.IsNullOrWhiteSpace(user.Email) ? user.Email : null,
        string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim());

    public string NameOr(string unnamed) => DisplayName ?? unnamed;
}
