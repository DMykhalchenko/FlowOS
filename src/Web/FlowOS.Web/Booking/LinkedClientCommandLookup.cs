// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Account;
using FlowOS.Web.CRM;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Identity;
using ClientOrigin = FlowOS.Modules.CRM.Domain.ValueObjects.ClientOrigin;

namespace FlowOS.Web.Booking;

/// DEC-133 (#5894) — builds the <see cref="ResolveOrCreateLinkedClientCommand"/> a booking path needs from
/// the ACCOUNT, not from the sign-in claims. The claims-based version every path used was
/// <c>ClaimTypes.Email ?? ClaimTypes.Name</c>, and for a phone-keyed account (DEC-116 (ruling 3 is DEC-117's): UserName = phone, no
/// email) that handed the phone number to the CRM as an email, which refused it — every booking by such a
/// person failed, on prod, as an unhandled circuit exception.
///
/// <para>Email is the account's own CONFIRMED one, or null (#11606): the CRM links the space's record with that address to the account, so an
/// address typed into a new account and never confirmed must not bind it to someone else's record — the rule DEC-133 already applies to an unconfirmed phone. Phone is the confirmed one (#5017, via
/// <see cref="LinkedClientIdentityResolver"/>); when there is no email at all it falls back to the account's
/// phone key, because that is then the only way the studio can reach the person — the account was opened
/// with it.</para>
///
/// <para>Reads through its own child scope (ADR-0014): <c>BookingPage</c> injects this on the circuit, and a
/// <c>UserManager</c> resolved there would share the circuit's Identity <c>DbContext</c> with every other
/// component on screen.</para>
public sealed class LinkedClientCommandLookup : ILinkedClientCommandLookup
{
    private readonly IServiceScopeFactory _scopeFactory;

    public LinkedClientCommandLookup(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<ResolveOrCreateLinkedClientCommand> ForAsync(
        TenantId tenantId, PlatformActorId actorId, ClientOrigin origin, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var user = await sp.GetRequiredService<UserManager<FlowOSUser>>()
            .FindByIdAsync(actorId.Value.ToString()).ConfigureAwait(false);
        var (displayName, _) = await LinkedClientIdentityResolver.ResolveAsync(
            sp.GetRequiredService<IStudentClient>(), sp.GetRequiredService<IPractitionerClient>(),
            user, actorId, cancellationToken).ConfigureAwait(false);

        return Build(tenantId, actorId, user, displayName, origin);
    }

    /// <summary>
    /// #12190 — the command for an account already read, shared with the Telegram booking path so both build it alike: the contact and the
    /// name come from the one account-identity source, and the sign-in key (a phone, an e-mail or tg-&lt;id&gt;) is never an address or a name.
    /// </summary>
    public static ResolveOrCreateLinkedClientCommand Build(
        TenantId tenantId, PlatformActorId actorId, FlowOSUser? user, string? displayName, ClientOrigin origin)
    {
        var identity = user is null ? null : AccountIdentity.Of(user, displayName);
        var email = identity?.ConfirmedEmail;
        var phone = identity?.ConfirmedPhone;
        if (email is null)
            phone ??= user?.PhoneNumber;

        return new ResolveOrCreateLinkedClientCommand(tenantId, actorId, email, identity?.DisplayName ?? displayName, phone, origin);
    }
}
