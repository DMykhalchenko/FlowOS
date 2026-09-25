// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Subscriptions;

// Verifies a signed artefact against one of the two in-scope qualified-signature instruments (#5356,
// closing the gap #5354 deliberately left open on DocumentSigningRequest.RecordSignatureVerified /
// RecordVerificationFailed). A port, not the crypto itself, matching IBillingSignatureVerifier's shape:
// DiiaSignatureVerifier calls out to integration.diia.gov.ua, FileKeyVerifier validates a CAdES
// signature's certificate chain locally — both are I/O-bound or CPU-bound enough to want async, and
// neither belongs behind a synchronous seam the artefact-submission command handler would have to work around.
public interface ISignatureVerificationService
{
    Task<SignatureVerificationOutcome> VerifyAsync(
        SignatureProvider provider, byte[] signedArtifact, SigningIdentity expectedSigner, string expectedDocumentSha256,
        CancellationToken cancellationToken);
}

// The verifier's answer, carrying exactly what RecordSignatureVerified/RecordVerificationFailed need and
// nothing else — the caller never inspects a provider-specific detail, only this.
public readonly record struct SignatureVerificationOutcome
{
    public bool IsVerified { get; }
    public string? CertificateSubject { get; }
    public string? ArtifactStorageRef { get; }
    public DateTimeOffset? SignedAt { get; }
    public string? FailureReason { get; }

    private SignatureVerificationOutcome(
        bool isVerified, string? certificateSubject, string? artifactStorageRef, DateTimeOffset? signedAt, string? failureReason)
    {
        IsVerified = isVerified;
        CertificateSubject = certificateSubject;
        ArtifactStorageRef = artifactStorageRef;
        SignedAt = signedAt;
        FailureReason = failureReason;
    }

    public static SignatureVerificationOutcome Verified(string certificateSubject, string artifactStorageRef, DateTimeOffset signedAt)
    {
        if (string.IsNullOrWhiteSpace(certificateSubject))
            throw new InvalidOperationException("platform.signing.verification_certificate_subject_required");
        if (string.IsNullOrWhiteSpace(artifactStorageRef))
            throw new InvalidOperationException("platform.signing.verification_artifact_ref_required");

        return new SignatureVerificationOutcome(true, certificateSubject, artifactStorageRef, signedAt, null);
    }

    public static SignatureVerificationOutcome Failed(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new InvalidOperationException("platform.signing.verification_failure_reason_required");

        return new SignatureVerificationOutcome(false, null, null, null, reason);
    }
}
