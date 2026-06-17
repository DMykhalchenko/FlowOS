using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Taxonomy;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Web.Practitioner;

public interface IPractitionerClient
{
    Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task<PractitionerProfileDto> CreateProfileAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken);
    Task<PractitionerProfileDto> ActivateProfileAsync(PractitionerProfileId profileId, CancellationToken cancellationToken);
    Task<PractitionerProfileDto> AddDisciplineAsync(PractitionerProfileId profileId, string name, string category, CancellationToken cancellationToken);
    Task<PractitionerProfileDto> RemoveDisciplineAsync(PractitionerProfileId profileId, string name, CancellationToken cancellationToken);
    IReadOnlyList<DisciplineTaxonomyEntry> GetDisciplineTaxonomy();
    Task<PublicPractitionerProfileDto?> GetPublicProfileBySlugAsync(string slug, CancellationToken cancellationToken);
}

public sealed class PractitionerClient : IPractitionerClient
{
    private readonly GetOwnPractitionerProfileHandler _getOwnProfile;
    private readonly CreatePractitionerProfileHandler _create;
    private readonly ActivatePractitionerProfileHandler _activate;
    private readonly AddDisciplineHandler _addDiscipline;
    private readonly RemoveDisciplineHandler _removeDiscipline;
    private readonly GetDisciplineTaxonomyHandler _getTaxonomy;
    private readonly GetPublicProfileBySlugHandler _getPublicBySlug;

    public PractitionerClient(
        GetOwnPractitionerProfileHandler getOwnProfile,
        CreatePractitionerProfileHandler create,
        ActivatePractitionerProfileHandler activate,
        AddDisciplineHandler addDiscipline,
        RemoveDisciplineHandler removeDiscipline,
        GetDisciplineTaxonomyHandler getTaxonomy,
        GetPublicProfileBySlugHandler getPublicBySlug)
    {
        _getOwnProfile = getOwnProfile;
        _create = create;
        _activate = activate;
        _addDiscipline = addDiscipline;
        _removeDiscipline = removeDiscipline;
        _getTaxonomy = getTaxonomy;
        _getPublicBySlug = getPublicBySlug;
    }

    public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => _getOwnProfile.HandleAsync(new GetOwnPractitionerProfileQuery(actorId), cancellationToken);

    public Task<PractitionerProfileDto> CreateProfileAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
        => _create.HandleAsync(new CreatePractitionerProfileCommand(actorId, displayName), cancellationToken);

    public Task<PractitionerProfileDto> ActivateProfileAsync(PractitionerProfileId profileId, CancellationToken cancellationToken)
        => _activate.HandleAsync(new ActivatePractitionerProfileCommand(profileId), cancellationToken);

    public Task<PractitionerProfileDto> AddDisciplineAsync(PractitionerProfileId profileId, string name, string category, CancellationToken cancellationToken)
        => _addDiscipline.HandleAsync(new AddDisciplineCommand(profileId, name, category), cancellationToken);

    public Task<PractitionerProfileDto> RemoveDisciplineAsync(PractitionerProfileId profileId, string name, CancellationToken cancellationToken)
        => _removeDiscipline.HandleAsync(new RemoveDisciplineCommand(profileId, name), cancellationToken);

    public IReadOnlyList<DisciplineTaxonomyEntry> GetDisciplineTaxonomy()
        => _getTaxonomy.Handle();

    public Task<PublicPractitionerProfileDto?> GetPublicProfileBySlugAsync(string slug, CancellationToken cancellationToken)
        => _getPublicBySlug.HandleAsync(new GetPublicProfileBySlugQuery(slug), cancellationToken);
}
