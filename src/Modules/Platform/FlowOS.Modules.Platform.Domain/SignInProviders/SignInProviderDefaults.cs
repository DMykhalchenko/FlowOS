// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.SignInProviders;

// What a provider without a row of its own means (DEC-321). Google and Telegram already sign people in, so «no row» reads as verified;
// Facebook runs in the development mode of Meta (#4520), so «no row» reads as not verified until an operator marks it. A database made
// without the migration's seed (a test database, a fresh local one) then behaves like a migrated one.
public static class SignInProviderDefaults
{
    public static bool VerifiedWithoutRow(SignInProviderKind provider) => provider is not SignInProviderKind.Facebook;
}
