// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Infrastructure.Subscriptions;

// One per SignatureProvider (#5356): DiiaSignatureVerifier (not implemented this pass — blocked on the
// integration.diia.gov.ua third-party approval process, tracked separately as #5365) and FileKeyVerifier.
// SignatureVerificationService dispatches ISignatureVerificationService's single provider-parameterised
// call to whichever of these is registered for it.
//
// Public, not internal: SignatureVerificationService's constructor takes IEnumerable<IQualifiedSignatureVerifier>,
// and the DI container resolves that constructor via its PUBLIC signature — an internal parameter type on
// a public constructor is a compile error (CS0051), not just a visibility preference.
public interface IQualifiedSignatureVerifier
{
    SignatureProvider Provider { get; }

    Task<SignatureVerificationOutcome> VerifyAsync(
        byte[] signedArtifact, SigningIdentity expectedSigner, string expectedDocumentSha256, CancellationToken cancellationToken);
}
