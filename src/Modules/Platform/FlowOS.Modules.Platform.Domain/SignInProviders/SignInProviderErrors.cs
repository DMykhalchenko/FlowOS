// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.SignInProviders;

public static class SignInProviderErrors
{
    public const string ReasonRequired = "sign_in_provider.reason_required";
    public const string AlreadyVerified = "sign_in_provider.already_verified";
    public const string NotVerified = "sign_in_provider.not_verified";
    public const string ConcurrentChange = "sign_in_provider.concurrent_change";
}
