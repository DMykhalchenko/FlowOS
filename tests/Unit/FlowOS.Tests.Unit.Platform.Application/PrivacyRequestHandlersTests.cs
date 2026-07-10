using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Privacy;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public class PrivacyRequestHandlersTests
{
    [Fact]
    public async Task RequestDataExport_CreatesRequest_WhenNoneIsPending()
    {
        var repository = new FakePrivacyRequestRepository();
        var handler = new RequestDataExportHandler(repository);
        var actorId = PlatformActorId.New();

        await handler.HandleAsync(new RequestDataExportCommand(actorId), CancellationToken.None);

        var requests = await repository.GetAllByActorAsync(actorId, CancellationToken.None);
        var request = Assert.Single(requests);
        Assert.Equal("DataExport", request.RequestType.ToString());
    }

    [Fact]
    public async Task RequestDataExport_ThrowsAlreadyPending_WhenOneIsAlreadyRequested()
    {
        var repository = new FakePrivacyRequestRepository();
        var handler = new RequestDataExportHandler(repository);
        var actorId = PlatformActorId.New();
        await handler.HandleAsync(new RequestDataExportCommand(actorId), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new RequestDataExportCommand(actorId), CancellationToken.None));

        Assert.Equal("privacy.request_already_pending", ex.Message);
    }

    [Fact]
    public async Task RequestAccountDeletion_CreatesRequest_WhenNoneIsPending()
    {
        var repository = new FakePrivacyRequestRepository();
        var handler = new RequestAccountDeletionHandler(repository);
        var actorId = PlatformActorId.New();

        await handler.HandleAsync(new RequestAccountDeletionCommand(actorId), CancellationToken.None);

        var requests = await repository.GetAllByActorAsync(actorId, CancellationToken.None);
        var request = Assert.Single(requests);
        Assert.Equal("AccountDeletion", request.RequestType.ToString());
    }

    [Fact]
    public async Task RequestAccountDeletion_ThrowsAlreadyPending_WhenOneIsAlreadyRequested()
    {
        var repository = new FakePrivacyRequestRepository();
        var handler = new RequestAccountDeletionHandler(repository);
        var actorId = PlatformActorId.New();
        await handler.HandleAsync(new RequestAccountDeletionCommand(actorId), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new RequestAccountDeletionCommand(actorId), CancellationToken.None));

        Assert.Equal("privacy.request_already_pending", ex.Message);
    }

    [Fact]
    public async Task RequestDataExport_AndRequestAccountDeletion_AreIndependent()
    {
        var repository = new FakePrivacyRequestRepository();
        var actorId = PlatformActorId.New();
        await new RequestDataExportHandler(repository).HandleAsync(new RequestDataExportCommand(actorId), CancellationToken.None);

        // A pending export request must not block a deletion request for the same actor.
        await new RequestAccountDeletionHandler(repository).HandleAsync(new RequestAccountDeletionCommand(actorId), CancellationToken.None);

        var requests = await repository.GetAllByActorAsync(actorId, CancellationToken.None);
        Assert.Equal(2, requests.Count);
    }

    [Fact]
    public async Task GetMyPrivacyRequests_ReturnsOnlyTheCallingActorsRequests()
    {
        var repository = new FakePrivacyRequestRepository();
        var actorId = PlatformActorId.New();
        var otherActorId = PlatformActorId.New();
        await new RequestDataExportHandler(repository).HandleAsync(new RequestDataExportCommand(actorId), CancellationToken.None);
        await new RequestDataExportHandler(repository).HandleAsync(new RequestDataExportCommand(otherActorId), CancellationToken.None);

        var result = await new GetMyPrivacyRequestsQueryHandler(repository).HandleAsync(new GetMyPrivacyRequestsQuery(actorId), CancellationToken.None);

        var dto = Assert.Single(result);
        Assert.Equal("DataExport", dto.RequestType);
    }
}
