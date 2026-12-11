// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.SignInProviders;
using FlowOS.Modules.Platform.Domain.SignInProviders;

namespace FlowOS.Modules.Platform.Application.PlatformAdmin;

public sealed record GetSignInProvidersForOperatorQuery(OperatorContext Operator);

/// <summary>
/// One outside sign-in provider as the operator's card shows it (DEC-321, D37-K-I2, #7585): whether the platform verified it, when that
/// last changed (null while it rests on its default), and in how many active spaces it is enabled — the second condition of a button
/// on the doors. Null spaces means the provider has no per-space flag (Telegram), not zero.
/// </summary>
public sealed record SignInProviderState(SignInProviderKind Provider, bool Verified, DateTimeOffset? ChangedAtUtc, int? SpacesEnabled);

/// <summary>Counts and flags only, so no read-audit entry (ADR-0022 §2).</summary>
public sealed class GetSignInProvidersForOperatorHandler
{
    private readonly ISignInProviderVerificationStore _verifications;
    private readonly IPlatformAdminSignInProviderRepository _spaces;

    public GetSignInProvidersForOperatorHandler(ISignInProviderVerificationStore verifications, IPlatformAdminSignInProviderRepository spaces)
    {
        _verifications = verifications;
        _spaces = spaces;
    }

    public async Task<IReadOnlyList<SignInProviderState>> HandleAsync(GetSignInProvidersForOperatorQuery query, CancellationToken cancellationToken)
    {
        var verified = await _verifications.VerifiedAsync(cancellationToken).ConfigureAwait(false);
        var states = new List<SignInProviderState>();
        foreach (var provider in Enum.GetValues<SignInProviderKind>())
        {
            var row = await _verifications.FindAsync(provider, cancellationToken).ConfigureAwait(false);
            var spaces = await _spaces.CountActiveSpacesEnabledAsync(provider, cancellationToken).ConfigureAwait(false);
            states.Add(new SignInProviderState(provider, verified.Contains(provider), row?.ChangedAtUtc, spaces));
        }

        return states;
    }
}

/// <summary>
/// Counts every active space's sign-in flags — no tenant predicate, so <see cref="CrossTenantReadAttribute"/> keeps it inside an
/// <c>Application.PlatformAdmin</c> namespace (ADR-0022 §3).
/// </summary>
[CrossTenantRead]
public interface IPlatformAdminSignInProviderRepository
{
    /// <summary>Active spaces that enabled the provider on their doors; null for a provider a space cannot switch (Telegram).</summary>
    Task<int?> CountActiveSpacesEnabledAsync(SignInProviderKind provider, CancellationToken cancellationToken);
}
