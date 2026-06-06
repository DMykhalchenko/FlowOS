using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

public interface IWaitlistClient
{
    Task<WaitlistDto> JoinAsync(TenantId tenantId, ClientId clientId, SlotId slotId, int slotCapacity, CancellationToken cancellationToken);
    Task<WaitlistDto?> GetEntryAsync(TenantId tenantId, ClientId clientId, SlotId slotId, CancellationToken cancellationToken);
    Task LeaveAsync(TenantId tenantId, WaitlistEntryId entryId, CancellationToken cancellationToken);
}

public sealed class WaitlistClient : IWaitlistClient
{
    private readonly JoinWaitlistHandler _join;
    private readonly GetClientWaitlistEntryHandler _getEntry;
    private readonly LeaveWaitlistHandler _leave;

    public WaitlistClient(
        JoinWaitlistHandler join,
        GetClientWaitlistEntryHandler getEntry,
        LeaveWaitlistHandler leave)
    {
        _join = join;
        _getEntry = getEntry;
        _leave = leave;
    }

    public Task<WaitlistDto> JoinAsync(TenantId tenantId, ClientId clientId, SlotId slotId, int slotCapacity, CancellationToken cancellationToken)
        => _join.HandleAsync(new JoinWaitlistCommand(tenantId, clientId, slotId, slotCapacity), cancellationToken);

    public Task<WaitlistDto?> GetEntryAsync(TenantId tenantId, ClientId clientId, SlotId slotId, CancellationToken cancellationToken)
        => _getEntry.HandleAsync(new GetClientWaitlistEntryQuery(tenantId, clientId, slotId), cancellationToken);

    public Task LeaveAsync(TenantId tenantId, WaitlistEntryId entryId, CancellationToken cancellationToken)
        => _leave.HandleAsync(new LeaveWaitlistCommand(tenantId, entryId), cancellationToken);
}
