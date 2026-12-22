// SPDX-License-Identifier: Apache-2.0
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.CRM;

public interface IClientCardFactsClient
{
    Task<ClientCardFacts> GetAsync(TenantId tenantId, ClientDto client, PlatformActorId? viewer, CancellationToken cancellationToken);
}
