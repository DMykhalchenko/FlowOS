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

// One fresh scope per question: a Blazor circuit shares one DbContext, and a door asks while other components
// read (ADR-0014) — so this never holds the store of the circuit's own scope.
public sealed class SignInProviderAvailability : ISignInProviderAvailability
{
    private readonly IServiceScopeFactory _scopeFactory;

    public SignInProviderAvailability(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<bool> IsVerifiedAsync(SignInProviderKind provider, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ISignInProviderVerificationStore>();
        var verified = await store.VerifiedAsync(cancellationToken).ConfigureAwait(false);
        return verified.Contains(provider);
    }
}
