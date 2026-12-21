// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.CRM;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Overview;

public interface ISpaceOverviewClient
{
    Task<SpaceOverview> GetAsync(TenantId tenant, OverviewPeriod period, CancellationToken cancellationToken);
}
