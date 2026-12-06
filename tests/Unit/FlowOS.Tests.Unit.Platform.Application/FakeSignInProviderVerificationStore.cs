// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.SignInProviders;
using FlowOS.Modules.Platform.Domain.SignInProviders;

namespace FlowOS.Tests.Unit.Platform.Application;

internal sealed class FakeSignInProviderVerificationStore : ISignInProviderVerificationStore
{
    public List<SignInProviderVerification> Rows { get; } = [];
    public int SaveCount { get; private set; }

    public Task<SignInProviderVerification?> FindAsync(SignInProviderKind provider, CancellationToken cancellationToken) =>
        Task.FromResult(Rows.FirstOrDefault(r => r.Provider == provider));

    public void Add(SignInProviderVerification verification) => Rows.Add(verification);

    public Task<IReadOnlySet<SignInProviderKind>> VerifiedAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlySet<SignInProviderKind>>(Rows.Where(r => r.IsVerified).Select(r => r.Provider).ToHashSet());

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        return Task.CompletedTask;
    }
}
