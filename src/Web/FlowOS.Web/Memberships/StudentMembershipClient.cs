using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Web.Memberships;

public interface IStudentMembershipClient
{
    Task<MembershipDto?> GetActiveMembershipAsync(
        TenantId tenantId, Guid userId, CancellationToken cancellationToken);
}

public sealed class StudentMembershipClient : IStudentMembershipClient
{
    private readonly GetClientMembershipsQueryHandler _handler;

    public StudentMembershipClient(GetClientMembershipsQueryHandler handler) => _handler = handler;

    public async Task<MembershipDto?> GetActiveMembershipAsync(
        TenantId tenantId, Guid userId, CancellationToken cancellationToken)
    {
        var clientId = new MembershipClientId(userId);
        var paged = await _handler.HandleAsync(
            new GetClientMembershipsQuery(tenantId, clientId, PageRequest.Of(1, 50)),
            cancellationToken).ConfigureAwait(false);

        return paged.Items.FirstOrDefault(m => m.Status == "Active");
    }
}
