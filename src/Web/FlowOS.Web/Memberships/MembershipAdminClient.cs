using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Web.Memberships;

public interface IMembershipAdminClient
{
    Task<PagedResult<MembershipDto>> GetClientMembershipsAsync(TenantId tenantId, Guid clientId, int page, int pageSize, CancellationToken cancellationToken);
    Task<MembershipDto> CreateMembershipAsync(TenantId tenantId, Guid clientId, string planName, int visits, DateTimeOffset validFrom, DateTimeOffset validUntil, bool isUnlimited, CancellationToken cancellationToken);
    Task<MembershipDto> SuspendMembershipAsync(TenantId tenantId, Guid membershipId, string reasonCode, CancellationToken cancellationToken);
}

public sealed class MembershipAdminClient : IMembershipAdminClient
{
    private readonly GetClientMembershipsQueryHandler _getMemberships;
    private readonly CreateMembershipHandler _create;
    private readonly SuspendMembershipHandler _suspend;

    public MembershipAdminClient(
        GetClientMembershipsQueryHandler getMemberships,
        CreateMembershipHandler create,
        SuspendMembershipHandler suspend)
    {
        _getMemberships = getMemberships;
        _create = create;
        _suspend = suspend;
    }

    public Task<PagedResult<MembershipDto>> GetClientMembershipsAsync(
        TenantId tenantId,
        Guid clientId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
        => _getMemberships.HandleAsync(
            new GetClientMembershipsQuery(tenantId, new MembershipClientId(clientId), PageRequest.Of(page, pageSize)),
            cancellationToken);

    public Task<MembershipDto> CreateMembershipAsync(
        TenantId tenantId,
        Guid clientId,
        string planName,
        int visits,
        DateTimeOffset validFrom,
        DateTimeOffset validUntil,
        bool isUnlimited,
        CancellationToken cancellationToken)
        => _create.HandleAsync(
            new CreateMembershipCommand(tenantId, new MembershipClientId(clientId), planName, visits, validFrom, validUntil, isUnlimited),
            cancellationToken);

    public Task<MembershipDto> SuspendMembershipAsync(
        TenantId tenantId,
        Guid membershipId,
        string reasonCode,
        CancellationToken cancellationToken)
        => _suspend.HandleAsync(
            new SuspendMembershipCommand(tenantId, new MembershipId(membershipId), reasonCode),
            cancellationToken);
}
