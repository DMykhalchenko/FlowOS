using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;

namespace FlowOS.Web.Scheduling;

public interface IPractitionerScheduleClient
{
    Task<IReadOnlyList<PractitionerCalendarDayDto>> GetCalendarAsync(
        IReadOnlyList<TenantId> tenantIds,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken);
}

public sealed class PractitionerScheduleClient : IPractitionerScheduleClient
{
    private readonly GetPractitionerCalendarHandler _handler;

    public PractitionerScheduleClient(GetPractitionerCalendarHandler handler) => _handler = handler;

    public Task<IReadOnlyList<PractitionerCalendarDayDto>> GetCalendarAsync(
        IReadOnlyList<TenantId> tenantIds,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken)
        => _handler.HandleAsync(new GetPractitionerCalendarQuery(tenantIds, from, to), cancellationToken);
}
