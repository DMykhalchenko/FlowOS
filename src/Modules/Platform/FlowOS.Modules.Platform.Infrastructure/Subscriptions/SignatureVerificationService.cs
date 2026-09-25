// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Infrastructure.Subscriptions;

// The ISignatureVerificationService the Application layer depends on (#5356). Dispatches by
// SignatureProvider to whichever IQualifiedSignatureVerifier is registered for it — the port takes the
// provider as a runtime parameter (the caller reads it off the aggregate, it is not known at compile
// time), so this composite exists to turn that value into the one adapter that knows how
// to check it, mirroring how PlatformBillingProviderServiceCollectionExtensions picks one acquirer, except
// here BOTH providers must be reachable at once rather than one active choice.
public sealed class SignatureVerificationService : ISignatureVerificationService
{
    private readonly IReadOnlyDictionary<SignatureProvider, IQualifiedSignatureVerifier> _verifiers;

    public SignatureVerificationService(IEnumerable<IQualifiedSignatureVerifier> verifiers)
    {
        _verifiers = verifiers.ToDictionary(v => v.Provider);
    }

    public Task<SignatureVerificationOutcome> VerifyAsync(
        SignatureProvider provider, byte[] signedArtifact, SigningIdentity expectedSigner, string expectedDocumentSha256,
        CancellationToken cancellationToken)
    {
        // Not a verification failure (that is the OUTCOME type's job) — a provider named on the request
        // that has no adapter registered is a configuration/deployment gap, exactly like
        // PlatformBillingProviders naming an acquirer nobody wired up. DiiaSignature answers this today,
        // deliberately, until integration.diia.gov.ua approval lands (#5365).
        if (!_verifiers.TryGetValue(provider, out var verifier))
            throw new InvalidOperationException("platform.signing.provider_not_configured");

        return verifier.VerifyAsync(signedArtifact, expectedSigner, expectedDocumentSha256, cancellationToken);
    }
}
