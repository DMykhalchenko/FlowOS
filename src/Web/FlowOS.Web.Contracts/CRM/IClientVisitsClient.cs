// SPDX-License-Identifier: Apache-2.0
using AttendanceClientId = FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.CRM;

public interface IClientVisitsClient
{
    // #8286 — per client of this studio: when they first and last came and how often, from the sealed classes they
    // were Present at as a Student. A client who never came is ABSENT from the result (no zero is invented).
    Task<IReadOnlyDictionary<Guid, ClientVisitSummary>> GetSummariesAsync(
        TenantId tenantId, IReadOnlyCollection<ClientDto> clients, CancellationToken cancellationToken);
}
