using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Media;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;

namespace FlowOS.Web.Scheduling;

// Thin Web client over the studio-instructor commands/queries (#1414). A studio instructor is a teacher
// without a platform account — just a display name the studio owns. Carries the create path used by the
// §4a create form and, since #3261, the tenant roster read that populates the class form's required
// instructor select.
public interface IStudioInstructorClient
{
    Task<StudioInstructorDto> CreateAsync(TenantId tenantId, string displayName, string? avatarUrl, CancellationToken cancellationToken);

    // #3261 — the tenant's roster, for the create/edit class form's required teacher select.
    Task<IReadOnlyList<StudioInstructorDto>> GetInstructorsAsync(TenantId tenantId, CancellationToken cancellationToken);

    // #3336 — same shape as IHostCalendarClient.UploadHallPhotoAsync: uploads under the TENANT's media
    // scope (the instructor has no platform account of its own to scope a Platform-kind upload to) and
    // returns the /media/{ref} the create command stores as AvatarUrl.
    Task<string> UploadInstructorAvatarAsync(Guid tenantId, string contentType, Stream stream, CancellationToken cancellationToken);
}

public sealed class StudioInstructorClient : IStudioInstructorClient
{
    private readonly CreateStudioInstructorHandler _create;
    private readonly GetStudioInstructorsHandler _list;
    private readonly MediaUploadService _uploads;

    public StudioInstructorClient(CreateStudioInstructorHandler create, GetStudioInstructorsHandler list, MediaUploadService uploads)
    {
        _create = create;
        _list = list;
        _uploads = uploads;
    }

    public Task<StudioInstructorDto> CreateAsync(TenantId tenantId, string displayName, string? avatarUrl, CancellationToken cancellationToken)
        => _create.HandleAsync(new CreateStudioInstructorCommand(tenantId, displayName, avatarUrl), cancellationToken);

    public Task<IReadOnlyList<StudioInstructorDto>> GetInstructorsAsync(TenantId tenantId, CancellationToken cancellationToken)
        => _list.HandleAsync(new GetStudioInstructorsQuery(tenantId), cancellationToken);

    public async Task<string> UploadInstructorAvatarAsync(Guid tenantId, string contentType, Stream stream, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        var mediaRef = await _uploads.UploadAsync(
            new MediaContent(buffer.ToArray(), contentType),
            MediaScope.ForTenant(new TenantId(tenantId)),
            cancellationToken).ConfigureAwait(false);
        return $"/media/{mediaRef}";
    }
}
