using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;

namespace FlowOS.Web.Practitioner;

public interface ITrustLedgerClient
{
    Task<TrustLedgerSummaryDto?> GetOwnLedgerAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task<TrustLedgerSummaryDto> OpenLedgerAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}

public sealed class TrustLedgerClient : ITrustLedgerClient
{
    private readonly GetTrustLedgerHandler _get;
    private readonly OpenTrustLedgerHandler _open;

    public TrustLedgerClient(GetTrustLedgerHandler get, OpenTrustLedgerHandler open)
    {
        _get = get;
        _open = open;
    }

    public Task<TrustLedgerSummaryDto?> GetOwnLedgerAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => _get.HandleAsync(new GetTrustLedgerQuery(actorId), cancellationToken);

    public Task<TrustLedgerSummaryDto> OpenLedgerAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => _open.HandleAsync(new OpenTrustLedgerCommand(actorId), cancellationToken);
}
