// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Media;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Profile;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Scheduling;

// Thin Web client over the studio-instructor commands/queries (#1414). A studio instructor is a teacher
// without a platform account — just a display name the studio owns. Carries the create path used by the
// §4a create form and, since #3261, the tenant roster read that populates the class form's required
// instructor select.
public interface IStudioInstructorClient
{
    Task<StudioInstructorDto> CreateAsync(TenantId tenantId, string displayName, string? avatarUrl, CancellationToken cancellationToken);

    // #7443 — «+ Додати інструктора» (D21-N2): a name and an optional phone.
    Task<StudioInstructorDto> CreateWithPhoneAsync(TenantId tenantId, string displayName, string? phone, CancellationToken cancellationToken);

    // #7443 — the leader's sheet: «Імʼя», «Телефон» and «Показувати на сторінці» (D23-L2).
    Task UpdateAsync(TenantId tenantId, Guid instructorId, string displayName, string? phone, CancellationToken cancellationToken);

    Task SetShowOnPublicPageAsync(TenantId tenantId, Guid instructorId, bool show, CancellationToken cancellationToken);

    // #7443 — «Прибрати» of the removal sheet (D23-L4): the archive. Throws InstructorHasFutureClassesException (with the count) while classes remain.
    Task ArchiveAsync(TenantId tenantId, Guid instructorId, CancellationToken cancellationToken);

    // #7443 — «Замінити на N заняттях» (D23-L4/K5): every class the instructor has not finished leading goes to another instructor; returns how many moved.
    Task<int> ReplaceFutureClassesAsync(TenantId tenantId, Guid fromInstructorId, Guid toInstructorId, CancellationToken cancellationToken);

    // #3261 — the tenant's roster, for the create/edit class form's required teacher select.
    Task<IReadOnlyList<StudioInstructorDto>> GetInstructorsAsync(TenantId tenantId, CancellationToken cancellationToken);

    // #7443 — the leaders list of the space: the roster with what each still leads (DEC-258 D23-L1).
    Task<IReadOnlyList<StudioLeaderDto>> GetLeadersAsync(TenantId tenantId, CancellationToken cancellationToken);

    // #4750 — the scoped exception to DEC #3335's no-delete stance: removes an unlinked, unreferenced
    // placeholder row. Throws (surfaced by the roster as an error toast) when the row is linked or still
    // referenced by a ScheduleSlot.
    Task DeleteAsync(TenantId tenantId, Guid instructorId, CancellationToken cancellationToken);

    // #3336 — same shape as IHostCalendarClient.UploadHallPhotoAsync: uploads under the TENANT's media
    // scope (the instructor has no platform account of its own to scope a Platform-kind upload to) and
    // returns the /media/{ref} the create command stores as AvatarUrl.
    Task<string> UploadInstructorAvatarAsync(Guid tenantId, string contentType, Stream stream, CancellationToken cancellationToken);
}

// Each operation resolves its handler/service from a fresh DI child scope instead of
// constructor-injecting them, so overlapping calls from a page and its children never share
// (and race on) the one circuit-scoped DbContext — the hazard behind #2453. See ADR-0014,
// StudioSettingsClient.
public sealed class StudioInstructorClient : IStudioInstructorClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public StudioInstructorClient(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<StudioInstructorDto> CreateAsync(TenantId tenantId, string displayName, string? avatarUrl, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<CreateStudioInstructorHandler>();
        return await handler.HandleAsync(new CreateStudioInstructorCommand(tenantId, displayName, avatarUrl), cancellationToken).ConfigureAwait(false);
    }

    public async Task<StudioInstructorDto> CreateWithPhoneAsync(TenantId tenantId, string displayName, string? phone, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<CreateStudioInstructorHandler>();
        return await handler.HandleAsync(new CreateStudioInstructorCommand(tenantId, displayName, null, phone), cancellationToken).ConfigureAwait(false);
    }

    public async Task UpdateAsync(TenantId tenantId, Guid instructorId, string displayName, string? phone, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<UpdateStudioInstructorHandler>();
        await handler.HandleAsync(
            new UpdateStudioInstructorCommand(tenantId, new StudioInstructorId(instructorId), displayName, phone), cancellationToken).ConfigureAwait(false);
    }

    public async Task SetShowOnPublicPageAsync(TenantId tenantId, Guid instructorId, bool show, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetStudioInstructorShowOnPublicPageHandler>();
        await handler.HandleAsync(
            new SetStudioInstructorShowOnPublicPageCommand(tenantId, new StudioInstructorId(instructorId), show), cancellationToken).ConfigureAwait(false);
    }

    public async Task ArchiveAsync(TenantId tenantId, Guid instructorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ArchiveStudioInstructorHandler>();
        await handler.HandleAsync(new ArchiveStudioInstructorCommand(tenantId, new StudioInstructorId(instructorId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<int> ReplaceFutureClassesAsync(TenantId tenantId, Guid fromInstructorId, Guid toInstructorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ReplaceInstructorOnFutureClassesHandler>();
        return await handler.HandleAsync(
            new ReplaceInstructorOnFutureClassesCommand(tenantId, new StudioInstructorId(fromInstructorId), new StudioInstructorId(toInstructorId)),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<StudioInstructorDto>> GetInstructorsAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetStudioInstructorsHandler>();
        return await handler.HandleAsync(new GetStudioInstructorsQuery(tenantId), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<StudioLeaderDto>> GetLeadersAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetStudioLeadersHandler>();
        var leaders = await handler.HandleAsync(new GetStudioLeadersQuery(tenantId), cancellationToken).ConfigureAwait(false);

        // A teacher with an account is drawn with the person's own face, as on the class card (#2681); the roster row's AvatarUrl only exists for an instructor without an account.
        var actors = leaders.Where(l => l.LinkedActorId.HasValue).Select(l => new PlatformActorId(l.LinkedActorId!.Value)).Distinct().ToList();
        if (actors.Count == 0)
            return leaders;

        var faces = await scope.ServiceProvider.GetRequiredService<IPersonAvatarClient>().GetManyAsync(actors, cancellationToken).ConfigureAwait(false);
        return [.. leaders.Select(l => l.LinkedActorId is { } actor && faces.TryGetValue(actor, out var face) ? l with { AvatarUrl = $"/media/{face}" } : l)];
    }

    public async Task DeleteAsync(TenantId tenantId, Guid instructorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<DeleteStudioInstructorHandler>();
        await handler.HandleAsync(
            new DeleteStudioInstructorCommand(tenantId, new StudioInstructorId(instructorId)),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<string> UploadInstructorAvatarAsync(Guid tenantId, string contentType, Stream stream, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var uploads = scope.ServiceProvider.GetRequiredService<MediaUploadService>();
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        var mediaRef = await uploads.UploadAsync(
            new MediaContent(buffer.ToArray(), contentType),
            MediaScope.ForTenant(new TenantId(tenantId)),
            cancellationToken).ConfigureAwait(false);
        return $"/media/{mediaRef}";
    }
}
