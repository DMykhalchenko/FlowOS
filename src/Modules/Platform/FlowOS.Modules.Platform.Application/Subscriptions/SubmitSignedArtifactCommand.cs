// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Subscriptions;

// #5356 — the signer's own artefact, submitted for verification. The one and only caller of
// DocumentSigningRequest.RecordSignatureVerified/RecordVerificationFailed: no other code path may reach
// those transitions, so a signed document can never be recorded as signed without passing through here.
public sealed record SubmitSignedArtifactCommand(DocumentSigningRequestId RequestId, byte[] Artifact);

public sealed class SubmitSignedArtifactHandler
{
    private readonly IDocumentSigningRequestRepository _requests;
    private readonly ISignatureVerificationService _verificationService;
    private readonly ISignedArtifactStore _artifacts;

    public SubmitSignedArtifactHandler(
        IDocumentSigningRequestRepository requests,
        ISignatureVerificationService verificationService,
        ISignedArtifactStore artifacts)
    {
        _requests = requests;
        _verificationService = verificationService;
        _artifacts = artifacts;
    }

    public async Task HandleAsync(SubmitSignedArtifactCommand command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var request = await _requests.FindByIdAsync(command.RequestId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("platform.signing.request_not_found");

        // Refused on the SAME key RecordSignatureVerified/RecordVerificationFailed would throw either
        // way, but BEFORE the verification call — a real round-trip to integration.diia.gov.ua for
        // DiiaSignature — rather than spending it on a request that cannot accept the result regardless.
        if (request.Status != SigningStatus.AwaitingSignature || request.Provider is not { } provider)
            throw new InvalidOperationException("platform.signing.invalid_transition");

        var outcome = await _verificationService
            .VerifyAsync(provider, command.Artifact, request.Signer, request.DocumentSha256, cancellationToken)
            .ConfigureAwait(false);

        if (outcome.IsVerified)
        {
            await _artifacts.PutAsync(
                outcome.ArtifactStorageRef!, command.Artifact, SigningDocumentContentTypes.Pkcs7Signature, cancellationToken)
                .ConfigureAwait(false);
            var proof = new SignatureProof(
                provider, outcome.CertificateSubject!, outcome.ArtifactStorageRef!, outcome.SignedAt!.Value, now);
            request.RecordSignatureVerified(proof, now);
        }
        else
        {
            request.RecordVerificationFailed(outcome.FailureReason!, now);
        }

        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
