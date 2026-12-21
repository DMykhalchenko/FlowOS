// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Feeds;
using FlowOS.Modules.Practitioner.Application.Feeds;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Feeds;

// Shared status DTO the settings body renders from — the SubscribeUrl is built here (base URI + token +
// the .ics route #4405 owns), never in the component, so the URL shape has one place to change.
public sealed record PublicCalendarFeedStatus(bool IsActive, string? SubscribeUrl, DateTimeOffset? IssuedAt, DateTimeOffset? RotatedAt);

public sealed record PublicCalendarFeedResult(bool Success, string? Error);

public interface IPublicCalendarFeedClient
{
    Task<PublicCalendarFeedStatus> GetPractitionerStatusAsync(PlatformActorId actorId, string webhookBaseUrl, CancellationToken cancellationToken);
    Task<PublicCalendarFeedResult> EnablePractitionerAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task<PublicCalendarFeedResult> RegeneratePractitionerAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task<PublicCalendarFeedResult> DisablePractitionerAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    Task<PublicCalendarFeedStatus> GetStudioStatusAsync(TenantId tenantId, string webhookBaseUrl, CancellationToken cancellationToken);
    Task<PublicCalendarFeedResult> EnableStudioAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task<PublicCalendarFeedResult> RegenerateStudioAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task<PublicCalendarFeedResult> DisableStudioAsync(TenantId tenantId, CancellationToken cancellationToken);
}
