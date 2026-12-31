// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Student;

namespace FlowOS.Web.Settings;

/// <param name="Phone">Masked, never the whole number.</param>
/// <param name="Passkeys">Null where the accounts cannot hold a key at all.</param>
/// <param name="Primary">The way the account was created with, when it is not the phone: it cannot be removed.</param>
public sealed record MySecurity(
    string? Phone,
    bool PhoneConfirmed,
    IReadOnlyList<MyPasskey>? Passkeys,
    MySignInWayState Telegram,
    MySignInWayState Google,
    MySignInWayState Facebook,
    string? Email,
    bool EmailConfirmed,
    bool HasPassword,
    SignInWay? Primary,
    ContactSharingDto Sharing);
