using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Privacy;

namespace FlowOS.Web.Privacy;

public interface IPrivacyRequestClient
{
    Task<IReadOnlyList<PrivacyRequestDto>> GetMyRequestsAsync(Guid actorId, CancellationToken cancellationToken);

    Task<PrivacyRequestResult> RequestDataExportAsync(Guid actorId, CancellationToken cancellationToken);

    Task<PrivacyRequestResult> RequestAccountDeletionAsync(Guid actorId, CancellationToken cancellationToken);
}

public sealed record PrivacyRequestResult(bool Success, string? ErrorCode = null)
{
    public static PrivacyRequestResult Ok() => new(true);
    public static PrivacyRequestResult Fail(string errorCode) => new(false, errorCode);
}

public sealed class PrivacyRequestClient : IPrivacyRequestClient
{
    private readonly GetMyPrivacyRequestsQueryHandler _getMyRequests;
    private readonly RequestDataExportHandler _requestDataExport;
    private readonly RequestAccountDeletionHandler _requestAccountDeletion;

    public PrivacyRequestClient(
        GetMyPrivacyRequestsQueryHandler getMyRequests,
        RequestDataExportHandler requestDataExport,
        RequestAccountDeletionHandler requestAccountDeletion)
    {
        _getMyRequests = getMyRequests;
        _requestDataExport = requestDataExport;
        _requestAccountDeletion = requestAccountDeletion;
    }

    public Task<IReadOnlyList<PrivacyRequestDto>> GetMyRequestsAsync(Guid actorId, CancellationToken cancellationToken)
        => _getMyRequests.HandleAsync(new GetMyPrivacyRequestsQuery(new PlatformActorId(actorId)), cancellationToken);

    public async Task<PrivacyRequestResult> RequestDataExportAsync(Guid actorId, CancellationToken cancellationToken)
    {
        try
        {
            await _requestDataExport.HandleAsync(new RequestDataExportCommand(new PlatformActorId(actorId)), cancellationToken).ConfigureAwait(false);
            return PrivacyRequestResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            return PrivacyRequestResult.Fail(ex.Message);
        }
    }

    public async Task<PrivacyRequestResult> RequestAccountDeletionAsync(Guid actorId, CancellationToken cancellationToken)
    {
        try
        {
            await _requestAccountDeletion.HandleAsync(new RequestAccountDeletionCommand(new PlatformActorId(actorId)), cancellationToken).ConfigureAwait(false);
            return PrivacyRequestResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            return PrivacyRequestResult.Fail(ex.Message);
        }
    }
}
