// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Media;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Platform.Application.Access;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Profile;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Scheduling;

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

        var ownership = scope.ServiceProvider.GetRequiredService<ISpaceOwnership>();
        var owners = new HashSet<Guid>();
        foreach (var actor in actors)
        {
            if (await ownership.IsOwnerAsync(actor, tenantId, cancellationToken).ConfigureAwait(false))
                owners.Add(actor.Value);
        }

        return [.. leaders.Select(l => l.LinkedActorId is not { } actor
            ? l
            : l with { AvatarUrl = faces.TryGetValue(actor, out var face) ? $"/media/{face}" : l.AvatarUrl, IsOwner = owners.Contains(actor) })];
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
            MediaScope.ForPublicTenant(new TenantId(tenantId)),
            cancellationToken).ConfigureAwait(false);
        return $"/media/{mediaRef}";
    }
}
