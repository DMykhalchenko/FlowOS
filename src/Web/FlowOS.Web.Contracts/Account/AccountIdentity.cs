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

    /// <summary>
    /// The name an account door builds a default from (a studio's name and address, a first profile): the person's own name, else the local
    /// part of a CONFIRMED address, else null — never the key, so a Telegram- or phone-keyed account with no name gets the door's own fallback.
    /// </summary>
    public string? DoorName => DisplayName ?? (ConfirmedEmail is { } address && address.IndexOf('@') is > 0 and var at ? address[..at] : null);

    /// <summary>
    /// How the account is shown where the person must recognise WHICH account it is (a passkey in the OS credential picker): a confirmed
    /// phone, then a confirmed address, then the name, then <paramref name="unnamed"/> — never <c>tg-…</c>.
    /// </summary>
    public string LabelOr(string unnamed) => ConfirmedPhone ?? ConfirmedEmail ?? DisplayName ?? unnamed;

    /// <summary>
    /// How a person is named to OTHER people where a record says who did something («підтвердив …», «вирішено · …»): the name, then a
    /// confirmed address, then a confirmed phone, then <paramref name="unnamed"/> — never the key.
    /// </summary>
    public string ShownAs(string unnamed) => DisplayName ?? ConfirmedEmail ?? ConfirmedPhone ?? unnamed;
}
