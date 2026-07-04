using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;

namespace FlowOS.Web.Memberships;

public sealed record StudioMembershipDto(
    Guid TenantId,
    string TenantName,
    MembershipDto Membership);

public interface IStudentMembershipClient
{
    // Cross-tenant by design (#2017) — a student's memberships span studios (mirrors the
    // student feed, DEC-031/033). One active membership per studio at most.
    Task<IReadOnlyList<StudioMembershipDto>> GetActiveMembershipsAsync(
        Guid userId, CancellationToken cancellationToken);
}

public sealed class StudentMembershipClient : IStudentMembershipClient
{
    private readonly GetClientMembershipsAcrossTenantsQueryHandler _handler;
    private readonly ITenantRepository _tenants;

    public StudentMembershipClient(GetClientMembershipsAcrossTenantsQueryHandler handler, ITenantRepository tenants)
    {
        _handler = handler;
        _tenants = tenants;
    }

    public async Task<IReadOnlyList<StudioMembershipDto>> GetActiveMembershipsAsync(
        Guid userId, CancellationToken cancellationToken)
    {
        var clientId = new MembershipClientId(userId);
        var memberships = await _handler.HandleAsync(
            new GetClientMembershipsAcrossTenantsQuery(clientId), cancellationToken).ConfigureAwait(false);

        var active = memberships.Where(m => m.Status == "Active").ToList();
        var result = new List<StudioMembershipDto>(active.Count);
        foreach (var m in active)
        {
            var tenant = await _tenants.FindAsync(new TenantId(m.TenantId), cancellationToken).ConfigureAwait(false);
            result.Add(new StudioMembershipDto(
                m.TenantId,
                tenant?.Name ?? string.Empty,
                new MembershipDto(m.Id, m.ClientId, m.PlanName, m.RemainingVisits, m.Status, m.ValidFrom, m.ValidUntil)));
        }
        return result;
    }
}
