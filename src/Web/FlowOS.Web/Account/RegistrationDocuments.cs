// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Booking;

namespace FlowOS.Web.Account;

internal static class RegistrationDocuments
{
    // #13580 (owner 2026-12-26) — the line under the key a person creates their account with is the acceptance, so every such door records the editions in force
    // before the account is written. Nothing is recorded while either document has no published edition. An account someone else creates for a person is not one of them.
    public static async Task AcceptDocumentsInForceAsync(
        this FlowOSUser user, IPlatformConsentResolver resolver, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (await resolver.ResolveAsync(ConsentChannel.SignIn, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false) is { } consent)
            user.AcceptPlatformDocuments(consent.TermsVersion, consent.PolicyVersion, consent.AtUtc);
    }

    public static Task AcceptDocumentsInForceAsync(this FlowOSUser user, IServiceProvider services, CancellationToken cancellationToken) =>
        user.AcceptDocumentsInForceAsync(
            services.GetRequiredService<IPlatformConsentResolver>(), services.GetRequiredService<TimeProvider>(), cancellationToken);
}
