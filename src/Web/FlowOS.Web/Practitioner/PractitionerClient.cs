using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Media;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Web.Practitioner;

public interface IPractitionerClient
{
    Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task<PractitionerProfileDto> CreateProfileAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken);
    Task<PractitionerProfileDto> ActivateProfileAsync(PractitionerProfileId profileId, CancellationToken cancellationToken);
    Task<PractitionerProfileDto> SetDisciplinesAsync(PractitionerProfileId profileId, IReadOnlyList<(string Name, string Category)> disciplines, CancellationToken cancellationToken);
    Task<PractitionerProfileDto> AddDisciplineAsync(PractitionerProfileId profileId, string name, string category, CancellationToken cancellationToken);
    Task<PractitionerProfileDto> RemoveDisciplineAsync(PractitionerProfileId profileId, string name, CancellationToken cancellationToken);
    IReadOnlyList<DisciplineTaxonomyEntry> GetDisciplineTaxonomy();
    Task<PublicPractitionerProfileDto?> GetPublicProfileBySlugAsync(string slug, CancellationToken cancellationToken);
    Task<PractitionerProfileDto> SetAvatarAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken);
    Task<PractitionerProfileDto> ClearAvatarAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken);
    Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken);
    Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken cancellationToken);
    Task<PracticeQualitiesDto?> GetPracticeQualitiesAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}

public sealed class PractitionerClient : IPractitionerClient
{
    private readonly GetOwnPractitionerProfileHandler _getOwnProfile;
    private readonly CreatePractitionerProfileHandler _create;
    private readonly ActivatePractitionerProfileHandler _activate;
    private readonly SetPractitionerDisciplinesHandler _setDisciplines;
    private readonly AddDisciplineHandler _addDiscipline;
    private readonly RemoveDisciplineHandler _removeDiscipline;
    private readonly GetDisciplineTaxonomyHandler _getTaxonomy;
    private readonly GetPublicProfileBySlugHandler _getPublicBySlug;
    private readonly MediaUploadService _uploads;
    private readonly SetPractitionerAvatarHandler _setAvatar;
    private readonly ClearPractitionerAvatarHandler _clearAvatar;
    private readonly SetPractitionerLocationHandler _setLocation;
    private readonly AddGalleryItemHandler _addGalleryItem;
    private readonly RemoveGalleryItemHandler _removeGalleryItem;
    private readonly GetPracticeQualitiesHandler _getPracticeQualities;

    public PractitionerClient(
        GetOwnPractitionerProfileHandler getOwnProfile,
        CreatePractitionerProfileHandler create,
        ActivatePractitionerProfileHandler activate,
        SetPractitionerDisciplinesHandler setDisciplines,
        AddDisciplineHandler addDiscipline,
        RemoveDisciplineHandler removeDiscipline,
        GetDisciplineTaxonomyHandler getTaxonomy,
        GetPublicProfileBySlugHandler getPublicBySlug,
        MediaUploadService uploads,
        SetPractitionerAvatarHandler setAvatar,
        ClearPractitionerAvatarHandler clearAvatar,
        SetPractitionerLocationHandler setLocation,
        AddGalleryItemHandler addGalleryItem,
        RemoveGalleryItemHandler removeGalleryItem,
        GetPracticeQualitiesHandler getPracticeQualities)
    {
        _getOwnProfile = getOwnProfile;
        _create = create;
        _activate = activate;
        _setDisciplines = setDisciplines;
        _addDiscipline = addDiscipline;
        _removeDiscipline = removeDiscipline;
        _getTaxonomy = getTaxonomy;
        _getPublicBySlug = getPublicBySlug;
        _uploads = uploads;
        _setAvatar = setAvatar;
        _clearAvatar = clearAvatar;
        _setLocation = setLocation;
        _addGalleryItem = addGalleryItem;
        _removeGalleryItem = removeGalleryItem;
        _getPracticeQualities = getPracticeQualities;
    }

    public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => _getOwnProfile.HandleAsync(new GetOwnPractitionerProfileQuery(actorId), cancellationToken);

    public Task<PractitionerProfileDto> CreateProfileAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
        => _create.HandleAsync(new CreatePractitionerProfileCommand(actorId, displayName), cancellationToken);

    public Task<PractitionerProfileDto> ActivateProfileAsync(PractitionerProfileId profileId, CancellationToken cancellationToken)
        => _activate.HandleAsync(new ActivatePractitionerProfileCommand(profileId), cancellationToken);

    public Task<PractitionerProfileDto> SetDisciplinesAsync(PractitionerProfileId profileId, IReadOnlyList<(string Name, string Category)> disciplines, CancellationToken cancellationToken)
        => _setDisciplines.HandleAsync(new SetPractitionerDisciplinesCommand(profileId, disciplines), cancellationToken);

    public Task<PractitionerProfileDto> AddDisciplineAsync(PractitionerProfileId profileId, string name, string category, CancellationToken cancellationToken)
        => _addDiscipline.HandleAsync(new AddDisciplineCommand(profileId, name, category), cancellationToken);

    public Task<PractitionerProfileDto> RemoveDisciplineAsync(PractitionerProfileId profileId, string name, CancellationToken cancellationToken)
        => _removeDiscipline.HandleAsync(new RemoveDisciplineCommand(profileId, name), cancellationToken);

    public IReadOnlyList<DisciplineTaxonomyEntry> GetDisciplineTaxonomy()
        => _getTaxonomy.Handle();

    public Task<PublicPractitionerProfileDto?> GetPublicProfileBySlugAsync(string slug, CancellationToken cancellationToken)
        => _getPublicBySlug.HandleAsync(new GetPublicProfileBySlugQuery(slug), cancellationToken);

    public async Task<PractitionerProfileDto> SetAvatarAsync(
        PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        var mediaRef = await _uploads.UploadAsync(
            new MediaContent(buffer.ToArray(), contentType),
            MediaScope.ForPlatform(actorId),
            cancellationToken).ConfigureAwait(false);
        return await _setAvatar.HandleAsync(
            new SetPractitionerAvatarCommand(actorId, mediaRef), cancellationToken).ConfigureAwait(false);
    }

    public Task<PractitionerProfileDto> ClearAvatarAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => _clearAvatar.HandleAsync(new ClearPractitionerAvatarCommand(actorId), cancellationToken);

    public Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
        => _setLocation.HandleAsync(new SetPractitionerLocationCommand(actorId, city), cancellationToken);

    public async Task<PractitionerProfileDto> AddGalleryItemAsync(
        PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        var mediaRef = await _uploads.UploadAsync(
            new MediaContent(buffer.ToArray(), contentType),
            MediaScope.ForPlatform(actorId),
            cancellationToken).ConfigureAwait(false);
        return await _addGalleryItem.HandleAsync(
            new AddGalleryItemCommand(actorId, mediaRef), cancellationToken).ConfigureAwait(false);
    }

    public Task<PractitionerProfileDto> RemoveGalleryItemAsync(
        PlatformActorId actorId, string itemRef, CancellationToken cancellationToken)
        => _removeGalleryItem.HandleAsync(new RemoveGalleryItemCommand(actorId, itemRef), cancellationToken);

    public Task<PracticeQualitiesDto?> GetPracticeQualitiesAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => _getPracticeQualities.HandleAsync(new GetPracticeQualitiesQuery(actorId), cancellationToken);
}
