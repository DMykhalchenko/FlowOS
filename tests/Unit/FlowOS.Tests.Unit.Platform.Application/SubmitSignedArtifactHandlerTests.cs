// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #5356: SubmitSignedArtifactHandler is the ONLY caller of RecordSignatureVerified/RecordVerificationFailed
// — these tests drive the command-to-aggregate-transition wiring through a substituted
// ISignatureVerificationService, per the issue's own acceptance criteria, never a live provider call.
public sealed class SubmitSignedArtifactHandlerTests
{
    private static readonly SubscriptionSubject Subject = SubscriptionSubject.Studio(new TenantId(Guid.NewGuid()));
    private static readonly DateTimeOffset Now = new(2026, 9, 7, 12, 0, 0, TimeSpan.Zero);
    private static readonly SigningIdentity Signer = new("Наталя Коваль", SignerRole.AccountHolder, null);
    private static readonly byte[] Artifact = [1, 2, 3];
    private const string DocumentSha256 = "53a3e43502b80d90a05ebdbd77ca82e78f8b300bdfb741595bd82fc537dacd81";

    [Fact]
    public async Task Handle_AVerifiedArtifact_RecordsSignatureVerified_AndStoresTheArtifact()
    {
        var request = MakeAwaitingRequest(SignatureProvider.FileKey);
        var requests = new FakeDocumentSigningRequestRepository(request);
        var artifacts = new FakeSignedArtifactStore();
        var verification = Substitute.For<ISignatureVerificationService>();
        verification.VerifyAsync(SignatureProvider.FileKey, Artifact, Signer, DocumentSha256, Arg.Any<CancellationToken>())
            .Returns(SignatureVerificationOutcome.Verified("CN=Наталя Коваль", "filekey/abc123/def456", Now.AddMinutes(-1)));
        var handler = new SubmitSignedArtifactHandler(requests, verification, artifacts);

        await handler.HandleAsync(new SubmitSignedArtifactCommand(request.Id, Artifact), Now, CancellationToken.None);

        Assert.Equal(SigningStatus.Signed, request.Status);
        Assert.NotNull(request.Proof);
        Assert.Equal("CN=Наталя Коваль", request.Proof!.Value.CertificateSubject);
        Assert.Equal("filekey/abc123/def456", request.Proof!.Value.ArtifactStorageRef);
        Assert.Equal(Now, request.Proof!.Value.VerifiedAt);
        Assert.Single(request.DomainEvents.OfType<DocumentSigned>());
        Assert.Equal(Artifact, artifacts.Stored["filekey/abc123/def456"]);
        Assert.Equal(1, requests.SaveCount);
    }

    [Fact]
    public async Task Handle_AFailedVerification_RecordsVerificationFailed_AndDoesNotStoreTheArtifact()
    {
        var request = MakeAwaitingRequest(SignatureProvider.FileKey);
        var requests = new FakeDocumentSigningRequestRepository(request);
        var artifacts = new FakeSignedArtifactStore();
        var verification = Substitute.For<ISignatureVerificationService>();
        verification.VerifyAsync(SignatureProvider.FileKey, Artifact, Signer, DocumentSha256, Arg.Any<CancellationToken>())
            .Returns(SignatureVerificationOutcome.Failed("platform.signing.filekey_untrusted_chain"));
        var handler = new SubmitSignedArtifactHandler(requests, verification, artifacts);

        await handler.HandleAsync(new SubmitSignedArtifactCommand(request.Id, Artifact), Now, CancellationToken.None);

        Assert.Equal(SigningStatus.VerificationFailed, request.Status);
        Assert.Equal("platform.signing.filekey_untrusted_chain", request.FailureReason);
        Assert.Empty(artifacts.Stored);
        Assert.Equal(1, requests.SaveCount);
    }

    [Fact]
    public async Task Handle_ARequestNotAwaitingSignature_Refuses_WithoutCallingTheVerifier()
    {
        var request = DocumentSigningRequest.Request(
            SubscriptionId.New(), Subject, DocumentKind.LicenceContract, 1, Signer, null, DocumentSha256, Now.AddMinutes(-5));
        var requests = new FakeDocumentSigningRequestRepository(request);
        var artifacts = new FakeSignedArtifactStore();
        var verification = Substitute.For<ISignatureVerificationService>();
        var handler = new SubmitSignedArtifactHandler(requests, verification, artifacts);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new SubmitSignedArtifactCommand(request.Id, Artifact), Now, CancellationToken.None));

        Assert.Equal("platform.signing.invalid_transition", ex.Message);
        _ = verification.DidNotReceiveWithAnyArgs().VerifyAsync(default, default!, default, default!, default);
        Assert.Equal(0, requests.SaveCount);
    }

    [Fact]
    public async Task Handle_AnUnknownRequestId_Throws()
    {
        var requests = new FakeDocumentSigningRequestRepository();
        var artifacts = new FakeSignedArtifactStore();
        var verification = Substitute.For<ISignatureVerificationService>();
        var handler = new SubmitSignedArtifactHandler(requests, verification, artifacts);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new SubmitSignedArtifactCommand(DocumentSigningRequestId.New(), Artifact), Now, CancellationToken.None));

        Assert.Equal("platform.signing.request_not_found", ex.Message);
    }

    private static DocumentSigningRequest MakeAwaitingRequest(SignatureProvider provider)
    {
        var request = DocumentSigningRequest.Request(
            SubscriptionId.New(), Subject, DocumentKind.LicenceContract, 1, Signer, null, DocumentSha256, Now.AddMinutes(-5));
        request.BeginSigningSession(provider, Now.AddMinutes(-1));
        return request;
    }
}
