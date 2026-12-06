// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.SignInProviders;

namespace FlowOS.Modules.Platform.Application.SignInProviders;

/// <summary>
/// The tracked flag of one provider. Shares the unit of work with the operator audit trail (ADR-0022), so
/// <see cref="SaveChangesAsync"/> commits the flag and its audit entry together or none.
/// </summary>
public interface ISignInProviderVerificationStore
{
    Task<SignInProviderVerification?> FindAsync(SignInProviderKind provider, CancellationToken cancellationToken);

    void Add(SignInProviderVerification verification);

    /// <summary>The providers the platform verified right now. A provider with no row, or a withdrawn one, is not in it.</summary>
    Task<IReadOnlySet<SignInProviderKind>> VerifiedAsync(CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
