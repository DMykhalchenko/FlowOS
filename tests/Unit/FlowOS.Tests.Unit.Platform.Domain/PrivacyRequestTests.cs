using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Privacy;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

public class PrivacyRequestTests
{
    [Fact]
    public void Request_DataExport_SetsStateAndRaisesDataExportRequested()
    {
        var actorId = PlatformActorId.New();
        var now = DateTimeOffset.UtcNow;

        var request = PrivacyRequest.Request(actorId, PrivacyRequestType.DataExport, now);

        Assert.Equal(actorId, request.ActorId);
        Assert.Equal(PrivacyRequestType.DataExport, request.RequestType);
        Assert.Equal(PrivacyRequestStatus.Requested, request.Status);
        Assert.Equal(now, request.RequestedAtUtc);
        var raised = Assert.Single(request.DomainEvents);
        var evt = Assert.IsType<DataExportRequested>(raised);
        Assert.Equal(actorId, evt.ActorId);
        Assert.Equal(request.Id, evt.RequestId);
    }

    [Fact]
    public void Request_AccountDeletion_RaisesAccountDeletionRequested()
    {
        var actorId = PlatformActorId.New();
        var now = DateTimeOffset.UtcNow;

        var request = PrivacyRequest.Request(actorId, PrivacyRequestType.AccountDeletion, now);

        Assert.Equal(PrivacyRequestType.AccountDeletion, request.RequestType);
        var raised = Assert.Single(request.DomainEvents);
        var evt = Assert.IsType<AccountDeletionRequested>(raised);
        Assert.Equal(actorId, evt.ActorId);
        Assert.Equal(request.Id, evt.RequestId);
    }

    [Fact]
    public void ClearDomainEvents_EmptiesTheCollection()
    {
        var request = PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.DataExport, DateTimeOffset.UtcNow);

        request.ClearDomainEvents();

        Assert.Empty(request.DomainEvents);
    }
}
