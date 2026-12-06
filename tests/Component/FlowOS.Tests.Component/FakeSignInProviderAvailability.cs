// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.SignInProviders;
using FlowOS.Web.Account;

namespace FlowOS.Tests.Component;

// The platform's flag «verified» (DEC-321): every provider is verified unless a test withdraws it.
internal sealed class FakeSignInProviderAvailability : ISignInProviderAvailability
{
    public HashSet<SignInProviderKind> Withdrawn { get; } = [];

    public Task<bool> IsVerifiedAsync(SignInProviderKind provider, CancellationToken cancellationToken) =>
        Task.FromResult(!Withdrawn.Contains(provider));
}
