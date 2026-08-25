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

// Each operation resolves its handler from a fresh DI child scope rather than constructor-injecting them,
// so an overlapping read from this settings body never shares (and races on) the circuit-scoped DbContext
// of either module (ADR-0014, twin of TelegramAdminClient/StudioSettingsClient). One client spans both
// scopes because the settings body itself is one shared component (PaymentsSettingsBody precedent) that
// picks Practitioner vs Studio by which parameter is set, not two separate bodies.
public sealed class PublicCalendarFeedClient : IPublicCalendarFeedClient
{
    private const FeedKind Kind = FeedKind.PublicCalendar;

    private readonly IServiceScopeFactory _scopeFactory;

    public PublicCalendarFeedClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<PublicCalendarFeedStatus> GetPractitionerStatusAsync(PlatformActorId actorId, string webhookBaseUrl, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetPractitionerFeedTokenForActorHandler>();
        var dto = await handler.HandleAsync(new GetPractitionerFeedTokenForActorQuery(actorId, Kind), cancellationToken).ConfigureAwait(false);
        return ToStatus(dto.IsActive, dto.SubscribeToken, dto.IssuedAt, dto.RotatedAt, webhookBaseUrl);
    }

    public async Task<PublicCalendarFeedResult> EnablePractitionerAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<EnablePractitionerFeedTokenHandler>();
        var result = await handler.HandleAsync(new EnablePractitionerFeedTokenCommand(actorId, Kind), cancellationToken).ConfigureAwait(false);
        return new PublicCalendarFeedResult(result.Success, result.Error);
    }

    public async Task<PublicCalendarFeedResult> RegeneratePractitionerAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<RegeneratePractitionerFeedTokenHandler>();
        var result = await handler.HandleAsync(new RegeneratePractitionerFeedTokenCommand(actorId, Kind), cancellationToken).ConfigureAwait(false);
        return new PublicCalendarFeedResult(result.Success, result.Error);
    }

    public async Task<PublicCalendarFeedResult> DisablePractitionerAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<DisablePractitionerFeedTokenHandler>();
        await handler.DisableAsync(new DisablePractitionerFeedTokenCommand(actorId, Kind), cancellationToken).ConfigureAwait(false);
        return new PublicCalendarFeedResult(true, null);
    }

    public async Task<PublicCalendarFeedStatus> GetStudioStatusAsync(TenantId tenantId, string webhookBaseUrl, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetTenantFeedTokenForActorHandler>();
        var dto = await handler.HandleAsync(new GetTenantFeedTokenForActorQuery(tenantId, Kind), cancellationToken).ConfigureAwait(false);
        return ToStatus(dto.IsActive, dto.SubscribeToken, dto.IssuedAt, dto.RotatedAt, webhookBaseUrl);
    }

    public async Task<PublicCalendarFeedResult> EnableStudioAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<EnableTenantFeedTokenHandler>();
        var result = await handler.HandleAsync(new EnableTenantFeedTokenCommand(tenantId, Kind), cancellationToken).ConfigureAwait(false);
        return new PublicCalendarFeedResult(result.Success, result.Error);
    }

    public async Task<PublicCalendarFeedResult> RegenerateStudioAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<RegenerateTenantFeedTokenHandler>();
        var result = await handler.HandleAsync(new RegenerateTenantFeedTokenCommand(tenantId, Kind), cancellationToken).ConfigureAwait(false);
        return new PublicCalendarFeedResult(result.Success, result.Error);
    }

    public async Task<PublicCalendarFeedResult> DisableStudioAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<DisableTenantFeedTokenHandler>();
        await handler.DisableAsync(new DisableTenantFeedTokenCommand(tenantId, Kind), cancellationToken).ConfigureAwait(false);
        return new PublicCalendarFeedResult(true, null);
    }

    private static PublicCalendarFeedStatus ToStatus(bool isActive, string? token, DateTimeOffset? issuedAt, DateTimeOffset? rotatedAt, string webhookBaseUrl)
    {
        var subscribeUrl = isActive && token is not null ? $"{webhookBaseUrl.TrimEnd('/')}/feeds/ical/{token}.ics" : null;
        return new PublicCalendarFeedStatus(isActive, subscribeUrl, issuedAt, rotatedAt);
    }
}
