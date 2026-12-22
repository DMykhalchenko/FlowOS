// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.SignInProviders;
using FlowOS.Modules.Platform.Domain.SignInProviders;

namespace FlowOS.Web.Account;

/// <summary>
/// DEC-321 (D37-I2) — the platform's half of «verified ∧ enabled»: a provider the platform has not verified is
/// offered nowhere, so a person never sees a sign-in that does not work. The space's own switch is the other
/// half and is read where the tenant is known (the callbacks).
/// </summary>
public interface ISignInProviderAvailability
{
    Task<bool> IsVerifiedAsync(SignInProviderKind provider, CancellationToken cancellationToken);
}
