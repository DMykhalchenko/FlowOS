// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Account;
using FlowOS.Web.Presentation;
using FlowOS.Web.Student;
using FlowOS.Web.Telegram;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Settings;

// #13952 — the facts of the web's «Безпека» (SecuritySettingsBody), read for the app. SCOPE ISOLATION (ADR-0014): the accounts are read in a scope of their own.
internal sealed class MySecurityClient(
    IServiceScopeFactory scopes,
    IAuthenticationSchemeProvider schemes,
    IPlatformTelegramVerificationClient telegram,
    IContactSharingClient sharing) : IMySecurityClient
{
    public async Task<MySecurity> GetAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await users.FindByIdAsync(actor.Value.ToString()) ?? throw new InvalidOperationException("The account of a signed-in person was not found.");
        var logins = await users.GetLoginsAsync(user);
        var hasPassword = await users.HasPasswordAsync(user);
        var bound = await telegram.HasActiveBindingAsync(actor, cancellationToken);

        return new MySecurity(
            string.IsNullOrWhiteSpace(user.PhoneNumber) ? null : PhoneMask.Of(user.PhoneNumber),
            user.PhoneNumberConfirmed,
            await PasskeysAsync(users, user),
            StateOf(bound, telegram.IsAvailable),
            await ProviderAsync(logins, SocialAuthSchemes.Google),
            await ProviderAsync(logins, SocialAuthSchemes.Facebook),
            string.IsNullOrWhiteSpace(user.Email) ? null : user.Email,
            user.EmailConfirmed,
            hasPassword,
            SignInWaysReader.PrimaryOf(user, logins, !string.IsNullOrWhiteSpace(user.Email) && hasPassword),
            await sharing.GetAsync(actor, cancellationToken));
    }

    public async Task<ContactSharingDto> ShareAsync(PlatformActorId actor, TeacherContactDisclosureKind channel, ContactAudience audience, bool shared, CancellationToken cancellationToken)
    {
        await sharing.SetAsync(actor, channel, audience, shared, cancellationToken);
        return await sharing.GetAsync(actor, cancellationToken);
    }

    private static async Task<IReadOnlyList<MyPasskey>?> PasskeysAsync(UserManager<FlowOSUser> users, FlowOSUser user)
    {
        try
        {
            return [.. (await users.GetPasskeysAsync(user)).OrderBy(p => p.CreatedAt).Select(p => new MyPasskey(p.CreatedAt, p.IsBackedUp))];
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    private async Task<MySignInWayState> ProviderAsync(IList<UserLoginInfo> logins, string scheme) =>
        StateOf(logins.Any(l => l.LoginProvider == scheme), await schemes.GetSchemeAsync(scheme) is not null);

    private static MySignInWayState StateOf(bool linked, bool available) =>
        linked ? MySignInWayState.Linked : available ? MySignInWayState.NotLinked : MySignInWayState.Unavailable;
}
