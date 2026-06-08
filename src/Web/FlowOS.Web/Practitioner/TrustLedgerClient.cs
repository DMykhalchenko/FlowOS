using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;

namespace FlowOS.Web.Practitioner;

public interface ITrustLedgerClient
{
    Task<TrustLedgerSummaryDto?> GetOwnLedgerAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task<TrustLedgerSummaryDto> OpenLedgerAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task<IReadOnlyList<TrustLedgerEntryDto>> GetOwnEntriesAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}

public sealed class TrustLedgerClient : ITrustLedgerClient
{
    private readonly GetTrustLedgerHandler _get;
    private readonly OpenTrustLedgerHandler _open;
    private readonly GetTrustLedgerEntriesHandler _getEntries;

    public TrustLedgerClient(
        GetTrustLedgerHandler get,
        OpenTrustLedgerHandler open,
        GetTrustLedgerEntriesHandler getEntries)
    {
        _get = get;
        _open = open;
        _getEntries = getEntries;
    }

    public Task<TrustLedgerSummaryDto?> GetOwnLedgerAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => _get.HandleAsync(new GetTrustLedgerQuery(actorId), cancellationToken);

    public Task<TrustLedgerSummaryDto> OpenLedgerAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => _open.HandleAsync(new OpenTrustLedgerCommand(actorId), cancellationToken);

    public Task<IReadOnlyList<TrustLedgerEntryDto>> GetOwnEntriesAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => _getEntries.HandleAsync(new GetTrustLedgerEntriesQuery(actorId), cancellationToken);
}
