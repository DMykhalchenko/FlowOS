// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Media;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;
using FlowOS.Web.People;

namespace FlowOS.Web.Practitioner;

public sealed record HostCalendarDay(
    DateOnly Date,
    IReadOnlyList<HostCalendarLane> Lanes,
    IReadOnlyList<HallView> AllHalls);

public sealed record HostCalendarLane(Guid? HallId, string? HallName, IReadOnlyList<HostCalendarSlot> Slots);

public sealed record HostCalendarSlot(
    Guid Id, string Title,
    DateTimeOffset StartUtc, DateTimeOffset EndUtc,
    int Capacity, string Status, Guid? HallId, string? InstructorName);

public sealed record HallView(Guid Id, string Name, int Capacity, string? Equipment, string? PhotoUrl);

public interface IHostCalendarClient
{
    Task<HostCalendarDay> GetCalendarAsync(Guid tenantId, DateOnly date, CancellationToken cancellationToken);
    Task<IReadOnlyList<HallView>> GetHallsAsync(Guid tenantId, CancellationToken cancellationToken);
    Task<Guid> CreateHallAsync(Guid tenantId, string name, int capacity, string? equipment, string? photoUrl, CancellationToken cancellationToken);
    Task UpdateHallAsync(Guid tenantId, Guid hallId, string name, int capacity, string? equipment, string? photoUrl, CancellationToken cancellationToken);
    Task DeleteHallAsync(Guid tenantId, Guid hallId, CancellationToken cancellationToken);
    Task<string> UploadHallPhotoAsync(Guid tenantId, string contentType, Stream stream, CancellationToken cancellationToken);
}

// Each operation resolves its handler/service from a fresh DI child scope instead of
// constructor-injecting them, so overlapping calls from a page and its children never share
// (and race on) the one circuit-scoped DbContext — the hazard behind #2453. See ADR-0014,
// StudioSettingsClient.
public sealed class HostCalendarClient : IHostCalendarClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public HostCalendarClient(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<HostCalendarDay> GetCalendarAsync(Guid tenantId, DateOnly date, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetHostCalendarHandler>();
        var dto = await handler
            .HandleAsync(new GetHostCalendarQuery(new TenantId(tenantId), date), cancellationToken)
            .ConfigureAwait(false);
        return new HostCalendarDay(
            dto.Date,
            dto.Lanes.Select(l => new HostCalendarLane(
                l.HallId, l.HallName,
                l.Slots.Select(s => new HostCalendarSlot(
                    s.Id, s.Title, s.StartUtc, s.EndUtc,
                    s.Capacity, s.Status, s.HallId, s.InstructorName)).ToList())).ToList(),
            dto.AllHalls.Select(h => new HallView(h.Id, h.Name, h.Capacity, h.Equipment, h.PhotoUrl)).ToList());
    }

    public async Task<IReadOnlyList<HallView>> GetHallsAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetHallsHandler>();
        var dtos = await handler.HandleAsync(new GetHallsQuery(new TenantId(tenantId)), cancellationToken).ConfigureAwait(false);
        // #11449 — the same order as the scheduling wizards' list: by name, the id last.
        return dtos.ByName(h => h.Name, h => h.Id).Select(h => new HallView(h.Id, h.Name, h.Capacity, h.Equipment, h.PhotoUrl)).ToList();
    }

    public async Task<Guid> CreateHallAsync(Guid tenantId, string name, int capacity, string? equipment, string? photoUrl, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<CreateHallHandler>();
        var id = await handler.HandleAsync(
            new CreateHallCommand(new TenantId(tenantId), name, capacity, equipment, photoUrl),
            cancellationToken).ConfigureAwait(false);
        return id.Value;
    }

    public async Task UpdateHallAsync(Guid tenantId, Guid hallId, string name, int capacity, string? equipment, string? photoUrl, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<UpdateHallHandler>();
        await handler.HandleAsync(
            new UpdateHallCommand(new TenantId(tenantId), new HallId(hallId), name, capacity, equipment, photoUrl),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteHallAsync(Guid tenantId, Guid hallId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<DeleteHallHandler>();
        await handler.HandleAsync(new DeleteHallCommand(new TenantId(tenantId), new HallId(hallId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<string> UploadHallPhotoAsync(Guid tenantId, string contentType, Stream stream, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var uploads = scope.ServiceProvider.GetRequiredService<MediaUploadService>();
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        var mediaRef = await uploads.UploadAsync(
            new MediaContent(buffer.ToArray(), contentType),
            // PublicTenant, not Tenant (#4113, same fix as #4109): the hall photo is rendered on the
            // anonymous public booking page, so it must stay readable without a tenant claim.
            MediaScope.ForPublicTenant(new TenantId(tenantId)),
            cancellationToken).ConfigureAwait(false);
        return $"/media/{mediaRef}";
    }
}
