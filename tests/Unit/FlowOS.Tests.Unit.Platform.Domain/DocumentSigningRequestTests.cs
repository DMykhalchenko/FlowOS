using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// #4507, DEC-125 — the qualified-signature workflow for the licence contract and the recurring Акт.
// Signature FOLLOWS payment (owner ruling 2026-09-05); this aggregate only ever produces paper trail.
public sealed class DocumentSigningRequestTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 8, 12, 0, 0, TimeSpan.Zero);
    private const string ADocumentSha256 = "53a3e43502b80d90a05ebdbd77ca82e78f8b300bdfb741595bd82fc537dacd81";
    private static SubscriptionSubject AStudio() => SubscriptionSubject.Studio(TenantId.New());
    private static SigningIdentity ASigner() => new("Ірина Коваль", SignerRole.AuthorizedRepresentative, "12345678");

    private static DocumentSigningRequest ForLicenceContract() => DocumentSigningRequest.Request(
        SubscriptionId.New(), AStudio(), DocumentKind.LicenceContract, 1, ASigner(), invoiceId: null, ADocumentSha256, Now);

    private static DocumentSigningRequest ForPeriodAct() => DocumentSigningRequest.Request(
        SubscriptionId.New(), AStudio(), DocumentKind.PeriodAct, 1, ASigner(), SubscriptionInvoiceId.New(), ADocumentSha256, Now);

    [Fact]
    public void Request_ForLicenceContract_StartsPending_AndRaisesAnEvent()
    {
        var subscriptionId = SubscriptionId.New();
        var subject = AStudio();
        var signer = ASigner();

        var request = DocumentSigningRequest.Request(
            subscriptionId, subject, DocumentKind.LicenceContract, 1, signer, invoiceId: null, ADocumentSha256, Now);

        Assert.Equal(SigningStatus.Pending, request.Status);
        Assert.Null(request.InvoiceId);
        Assert.Equal(signer, request.Signer);
        var raised = Assert.IsType<DocumentSigningRequested>(Assert.Single(request.DomainEvents));
        Assert.Equal(subscriptionId, raised.SubscriptionId);
        Assert.Equal(subject, raised.Subject);
        Assert.Equal(DocumentKind.LicenceContract, raised.Kind);
    }

    [Fact]
    public void Request_ForPeriodAct_WithNoInvoiceId_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => DocumentSigningRequest.Request(
            SubscriptionId.New(), AStudio(), DocumentKind.PeriodAct, 1, ASigner(), invoiceId: null, ADocumentSha256, Now));
        Assert.Equal("platform.signing.act_requires_invoice", ex.Message);
    }

    [Fact]
    public void Request_ForLicenceContract_WithAnInvoiceId_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => DocumentSigningRequest.Request(
            SubscriptionId.New(), AStudio(), DocumentKind.LicenceContract, 1, ASigner(),
            SubscriptionInvoiceId.New(), ADocumentSha256, Now));
        Assert.Equal("platform.signing.contract_forbids_invoice", ex.Message);
    }

    [Fact]
    public void Request_WithNoSignerName_Throws()
    {
        var blankSigner = new SigningIdentity("  ", SignerRole.AccountHolder, TaxIdentifier: null);

        var ex = Assert.Throws<InvalidOperationException>(() => DocumentSigningRequest.Request(
            SubscriptionId.New(), AStudio(), DocumentKind.LicenceContract, 1, blankSigner, invoiceId: null, ADocumentSha256, Now));
        Assert.Equal("platform.signing.signer_name_required", ex.Message);
    }

    [Fact]
    public void Request_WithInvalidVersion_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => DocumentSigningRequest.Request(
            SubscriptionId.New(), AStudio(), DocumentKind.LicenceContract, 0, ASigner(), invoiceId: null, ADocumentSha256, Now));
        Assert.Equal("platform.signing.document_version_invalid", ex.Message);
    }

    [Fact]
    public void BeginSigningSession_MovesToAwaitingSignature_AndRecordsTheProvider()
    {
        var request = ForLicenceContract();
        request.ClearDomainEvents();

        request.BeginSigningSession(SignatureProvider.DiiaSignature, Now);

        Assert.Equal(SigningStatus.AwaitingSignature, request.Status);
        Assert.Equal(SignatureProvider.DiiaSignature, request.Provider);
        Assert.IsType<SigningSessionStarted>(Assert.Single(request.DomainEvents));
    }

    [Fact]
    public void BeginSigningSession_WhenNotPending_Throws()
    {
        var request = ForLicenceContract();
        request.BeginSigningSession(SignatureProvider.DiiaSignature, Now);

        var ex = Assert.Throws<InvalidOperationException>(
            () => request.BeginSigningSession(SignatureProvider.FileKey, Now));
        Assert.Equal("platform.signing.invalid_transition", ex.Message);
    }

    [Fact]
    public void RecordSignatureVerified_MarksSigned_AndStoresTheProof()
    {
        var request = ForPeriodAct();
        request.BeginSigningSession(SignatureProvider.FileKey, Now);
        request.ClearDomainEvents();
        var proof = new SignatureProof(SignatureProvider.FileKey, "CN=Ірина Коваль", "s3://acts/1", Now, Now);

        request.RecordSignatureVerified(proof, Now);

        Assert.Equal(SigningStatus.Signed, request.Status);
        Assert.Equal(proof, request.Proof);
        Assert.Equal(Now, request.FinalizedAt);
        var signed = Assert.IsType<DocumentSigned>(Assert.Single(request.DomainEvents));
        Assert.Equal(request.InvoiceId, signed.InvoiceId);
    }

    [Fact]
    public void RecordSignatureVerified_WhenProviderMismatches_Throws()
    {
        var request = ForLicenceContract();
        request.BeginSigningSession(SignatureProvider.DiiaSignature, Now);
        var wrongProviderProof = new SignatureProof(SignatureProvider.FileKey, "CN=X", "s3://x", Now, Now);

        var ex = Assert.Throws<InvalidOperationException>(
            () => request.RecordSignatureVerified(wrongProviderProof, Now));
        Assert.Equal("platform.signing.proof_provider_mismatch", ex.Message);
    }

    [Fact]
    public void RecordSignatureVerified_WhenNotAwaitingSignature_Throws()
    {
        var request = ForLicenceContract();
        var proof = new SignatureProof(SignatureProvider.DiiaSignature, "CN=X", "s3://x", Now, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => request.RecordSignatureVerified(proof, Now));
        Assert.Equal("platform.signing.invalid_transition", ex.Message);
    }

    [Fact]
    public void Request_SetsDocumentSha256()
    {
        var request = ForLicenceContract();

        Assert.Equal(ADocumentSha256, request.DocumentSha256);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-hex-at-all-not-hex-at-all-not-hex-at-all-not-hex-at-all-xx")] // 64 chars, not hex
    [InlineData("53a3e43502b80d90a05ebdbd77ca82e78f8b300bdfb741595bd82fc537dacd8")] // 63 chars
    [InlineData("53a3e43502b80d90a05ebdbd77ca82e78f8b300bdfb741595bd82fc537dacd811")] // 65 chars
    [InlineData("53A3E43502B80D90A05EBDBD77CA82E78F8B300BDFB741595BD82FC537DACD8")] // uppercase
    public void Request_WithAnInvalidDocumentHash_Throws(string? hash)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => DocumentSigningRequest.Request(
            SubscriptionId.New(), AStudio(), DocumentKind.LicenceContract, 1, ASigner(), invoiceId: null, hash!, Now));
        Assert.Equal("platform.signing.document_hash_invalid", ex.Message);
    }

    [Fact]
    public void RecordVerificationFailed_MarksFailed_AndRecordsTheReason()
    {
        var request = ForLicenceContract();
        request.BeginSigningSession(SignatureProvider.DiiaSignature, Now);
        request.ClearDomainEvents();

        request.RecordVerificationFailed("certificate chain untrusted", Now);

        Assert.Equal(SigningStatus.VerificationFailed, request.Status);
        Assert.Equal("certificate chain untrusted", request.FailureReason);
        Assert.Equal(1, request.AttemptCount);
        Assert.IsType<SignatureVerificationFailed>(Assert.Single(request.DomainEvents));
    }

    [Fact]
    public void RecordVerificationFailed_OnTheFifthAttempt_CancelsInsteadOfFailing()
    {
        var request = ForLicenceContract();
        request.BeginSigningSession(SignatureProvider.DiiaSignature, Now);

        for (var attempt = 1; attempt <= 4; attempt++)
        {
            request.RecordVerificationFailed($"attempt {attempt} failed", Now);
            request.Retry(Now);
        }
        request.ClearDomainEvents();

        request.RecordVerificationFailed("attempt 5 failed", Now);

        Assert.Equal(5, request.AttemptCount);
        Assert.Equal(SigningStatus.Cancelled, request.Status);
        Assert.Equal(Now, request.FinalizedAt);
        Assert.Collection(
            request.DomainEvents,
            e => Assert.IsType<SignatureVerificationFailed>(e),
            e =>
            {
                var cancelled = Assert.IsType<SigningRequestCancelled>(e);
                Assert.Equal("platform.signing.attempts_exhausted", cancelled.Reason);
            });
    }

    [Fact]
    public void Retry_FromVerificationFailed_MovesBackToAwaitingSignature_KeepingTheProvider()
    {
        var request = ForLicenceContract();
        request.BeginSigningSession(SignatureProvider.FileKey, Now);
        request.RecordVerificationFailed("certificate chain untrusted", Now);
        request.ClearDomainEvents();

        request.Retry(Now);

        Assert.Equal(SigningStatus.AwaitingSignature, request.Status);
        Assert.Equal(SignatureProvider.FileKey, request.Provider);
        var raised = Assert.IsType<SigningRetryStarted>(Assert.Single(request.DomainEvents));
        Assert.Equal(1, raised.AttemptCount);
    }

    [Fact]
    public void Retry_WhenNotVerificationFailed_Throws()
    {
        var request = ForLicenceContract();

        var ex = Assert.Throws<InvalidOperationException>(() => request.Retry(Now));
        Assert.Equal("platform.signing.invalid_transition", ex.Message);
    }

    [Fact]
    public void Cancel_WhenPending_MarksCancelled()
    {
        var request = ForLicenceContract();
        request.ClearDomainEvents();

        request.Cancel("subscription cancelled before signing", Now);

        Assert.Equal(SigningStatus.Cancelled, request.Status);
        Assert.IsType<SigningRequestCancelled>(Assert.Single(request.DomainEvents));
    }

    [Fact]
    public void Cancel_WhenAlreadySigned_Throws()
    {
        var request = ForLicenceContract();
        request.BeginSigningSession(SignatureProvider.DiiaSignature, Now);
        request.RecordSignatureVerified(new SignatureProof(SignatureProvider.DiiaSignature, "CN=X", "s3://x", Now, Now), Now);

        var ex = Assert.Throws<InvalidOperationException>(() => request.Cancel("too late", Now));
        Assert.Equal("platform.signing.already_finalized", ex.Message);
    }

    [Fact]
    public void Expire_WhenPending_WithNoTtlSet_Succeeds()
    {
        var request = ForLicenceContract();
        request.ClearDomainEvents();

        request.Expire(Now);

        Assert.Equal(SigningStatus.Expired, request.Status);
        Assert.IsType<SigningRequestExpired>(Assert.Single(request.DomainEvents));
    }

    [Fact]
    public void Expire_WhenAlreadySigned_Throws()
    {
        var request = ForLicenceContract();
        request.BeginSigningSession(SignatureProvider.DiiaSignature, Now);
        request.RecordSignatureVerified(new SignatureProof(SignatureProvider.DiiaSignature, "CN=X", "s3://x", Now, Now), Now);

        var ex = Assert.Throws<InvalidOperationException>(() => request.Expire(Now));
        Assert.Equal("platform.signing.invalid_transition", ex.Message);
    }
}
