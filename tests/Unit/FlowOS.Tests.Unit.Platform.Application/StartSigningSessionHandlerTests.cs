// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public sealed class StartSigningSessionHandlerTests
{
    private static readonly SubscriptionSubject Subject = SubscriptionSubject.Studio(new TenantId(Guid.NewGuid()));
    private static readonly DateTimeOffset Now = new(2026, 9, 7, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Handle_APendingRequest_MovesToAwaitingSignature_WithTheChosenProvider()
    {
        var request = DocumentSigningRequest.Request(
            SubscriptionId.New(), Subject, DocumentKind.LicenceContract, 1,
            new SigningIdentity("Наталя Коваль", SignerRole.AccountHolder, null), null,
            "53a3e43502b80d90a05ebdbd77ca82e78f8b300bdfb741595bd82fc537dacd81", Now.AddMinutes(-5));
        var requests = new FakeDocumentSigningRequestRepository(request);
        var handler = new StartSigningSessionHandler(requests);

        await handler.HandleAsync(new StartSigningSessionCommand(request.Id, SignatureProvider.FileKey), Now, CancellationToken.None);

        Assert.Equal(SigningStatus.AwaitingSignature, request.Status);
        Assert.Equal(SignatureProvider.FileKey, request.Provider);
        Assert.Equal(1, requests.SaveCount);
    }

    [Fact]
    public async Task Handle_ARequestNotAwaitingPending_Refuses()
    {
        var request = DocumentSigningRequest.Request(
            SubscriptionId.New(), Subject, DocumentKind.LicenceContract, 1,
            new SigningIdentity("Наталя Коваль", SignerRole.AccountHolder, null), null,
            "53a3e43502b80d90a05ebdbd77ca82e78f8b300bdfb741595bd82fc537dacd81", Now.AddMinutes(-5));
        request.BeginSigningSession(SignatureProvider.FileKey, Now);
        var requests = new FakeDocumentSigningRequestRepository(request);
        var handler = new StartSigningSessionHandler(requests);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new StartSigningSessionCommand(request.Id, SignatureProvider.FileKey), Now, CancellationToken.None));

        Assert.Equal("platform.signing.invalid_transition", ex.Message);
        Assert.Equal(0, requests.SaveCount);
    }

    [Fact]
    public async Task Handle_AnUnknownRequestId_Throws()
    {
        var requests = new FakeDocumentSigningRequestRepository();
        var handler = new StartSigningSessionHandler(requests);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new StartSigningSessionCommand(DocumentSigningRequestId.New(), SignatureProvider.FileKey), Now, CancellationToken.None));

        Assert.Equal("platform.signing.request_not_found", ex.Message);
    }
}
