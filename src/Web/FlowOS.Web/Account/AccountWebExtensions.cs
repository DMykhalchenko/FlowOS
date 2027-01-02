// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Account;

/// <summary>The host-only registrations of the Account area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class AccountWebExtensions
{
    public static IServiceCollection AddAccountWeb(this IServiceCollection services, IConfiguration configuration)
    {
        // #4513 — reads CRM's Client (phone + LinkedActorId), so it lives here rather than inside the Telegram
        // module's own DI wiring (Telegram must not reference CRM directly, AGENTS.md) even though the interface
        // it implements — ITelegramUpdateHandler — is the same one the module's own handlers register below.
        services.AddScoped<FlowOS.Web.Account.IActorPhoneVerification, FlowOS.Web.Account.ActorPhoneVerification>();

        services.AddScoped<FlowOS.Modules.CRM.Application.Commands.IPlatformActorDirectory, FlowOS.Web.Account.PlatformActorDirectory>();

        services.AddScoped<FlowOS.Web.Account.IAccountIdentityReader, FlowOS.Web.Account.AccountIdentityReader>();

        services.AddScoped<FlowOS.Web.Account.InvitationLandingResolver>();
        services.AddScoped<FlowOS.Web.Account.IInvitationClient, FlowOS.Web.Account.InvitationClient>();

        // #4151 — the owner-supplied prices and merchant requisites behind the public /pricing page. Absent
        // configuration is a supported state, not a misconfiguration: the page renders its no-price form. A
        // PRESENT but malformed one is not, and ValidateOnStart is what makes that fail the host instead of
        // the render — /pricing is anonymous, so a lazy binding error would be a 500 on a public page.
        services.AddOptions<FlowOS.Web.Account.VerificationStandOptions>()
            .Bind(configuration.GetSection(FlowOS.Web.Account.VerificationStandOptions.SectionName));

        // #5989 — cross-tenant integration failures and this process's worker heartbeats for /platform/integrations.
        services.AddScoped<FlowOS.Web.Account.ISignInProviderAvailability, FlowOS.Web.Account.SignInProviderAvailability>();

        services.AddScoped<FlowOS.Web.Account.IKnownDeviceSignInRecorder, FlowOS.Web.Account.KnownDeviceSignInRecorder>();

        // The chosen facet lives on the PERSON, not the circuit (#2583) — a fresh circuit is not a fresh person.
        // #5619 — the passkey offer banner's gating (zero passkeys + 7-day dismissal floor) and its dismiss verb.
        services.AddScoped<FlowOS.Web.Account.IPasskeyPromptClient, FlowOS.Web.Account.PasskeyPromptClient>();

        // #5720 — PersonalInfoSettingsBody's social-media-link read/write, off the circuit-scoped DbContext.
        services.AddScoped<FlowOS.Web.Account.IPersonalInfoIdentityClient, FlowOS.Web.Account.PersonalInfoIdentityClient>();

        return services;
    }
}
