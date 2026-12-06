// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.SignInProviders;

// The outside sign-in ways the platform verifies (DEC-321). Persisted as a STRING, so a new value is not a
// storage contract. Phone and e-mail are the platform's own and need no verification.
public enum SignInProviderKind
{
    Google,
    Facebook,
    Telegram,
}
