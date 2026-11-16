using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// DEC-326 (#7594): the person withdraws THEIR OWN deletion request, until the spaces are told.
public sealed class CancelMyPrivacyRequestHandlerTests
{
    private static async Task<(FakePrivacyRequestRepository Repository, PlatformActorId Actor, PrivacyRequest Request)> OpenAsync()
    {
        var repository = new FakePrivacyRequestRepository();
        var actor = PlatformActorId.New();
        await new RequestAccountDeletionHandler(repository).HandleAsync(new RequestAccountDeletionCommand(actor), CancellationToken.None);
        return (repository, actor, Assert.Single(await repository.GetAllByActorAsync(actor, CancellationToken.None)));
    }

    [Fact]
    public async Task TheOwner_CancelsTheirOpenRequest_AndItIsSaved()
    {
        var (repository, actor, request) = await OpenAsync();
        await new CancelMyPrivacyRequestHandler(repository, TimeProvider.System)
            .HandleAsync(new CancelMyPrivacyRequestCommand(actor, request.Id), CancellationToken.None);

        Assert.Equal(PrivacyRequestStatus.Cancelled, request.Status);
    }

    [Fact]
    public async Task AnotherPerson_GetsNotFound_AndNothingChanges()
    {
        var (repository, _, request) = await OpenAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new CancelMyPrivacyRequestHandler(repository, TimeProvider.System)
            .HandleAsync(new CancelMyPrivacyRequestCommand(PlatformActorId.New(), request.Id), CancellationToken.None));

        Assert.Equal("privacy.request_not_found", ex.Message);
        Assert.Equal(PrivacyRequestStatus.Requested, request.Status);
    }

    [Fact]
    public async Task AfterTheSpacesAreNotified_ItIsRefused_AndStaysOpen()
    {
        var (repository, actor, request) = await OpenAsync();
        var now = DateTimeOffset.UnixEpoch;
        request.ConfirmIdentity("op", now);
        request.RecordFound("op", now);
        request.RecordSpacesNotified("op", 1, 3, now);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new CancelMyPrivacyRequestHandler(repository, TimeProvider.System)
            .HandleAsync(new CancelMyPrivacyRequestCommand(actor, request.Id), CancellationToken.None));

        Assert.Equal("privacy.cancel_after_spaces_notified", ex.Message);
        Assert.Equal(PrivacyRequestStatus.Requested, request.Status);
    }

    [Fact]
    public async Task TheDtoOffersCancel_OnlyForAnOpenDeletionWithNoSpaceTold()
    {
        var (_, _, request) = await OpenAsync();
        Assert.True(PrivacyRequestDto.From(request).CanCancel);

        request.ConfirmIdentity("op", DateTimeOffset.UnixEpoch);
        request.RecordFound("op", DateTimeOffset.UnixEpoch);
        request.RecordSpacesNotified("op", 0, 2, DateTimeOffset.UnixEpoch);
        Assert.False(PrivacyRequestDto.From(request).CanCancel);

        var export = PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.DataExport, DateTimeOffset.UnixEpoch);
        Assert.False(PrivacyRequestDto.From(export).CanCancel);
    }
}
