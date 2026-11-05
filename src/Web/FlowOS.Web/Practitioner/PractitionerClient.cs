// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Media;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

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
    // NO avatar here (#2681). A face is the person's, not the role's — `IPersonAvatarClient` owns it.
    Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken);

    // #3887 — account-settings identity edit. Does not touch Slug (SetSlug is the deliberate, separate path).
    Task<PractitionerProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken);

    // #5129 — that separate path, now wired: the owner-editable public handle behind /p/{slug}.
    // Keyed by ProfileId (not actorId) because SetSlugCommand is, like SetDisciplines/Activate.
    // Returns nothing — SetSlugHandler has no DTO to give; the caller re-reads the profile if it
    // needs one. IsSlugAvailableAsync is the editor's advisory pre-flight; the guard that decides
    // is inside SetSlugAsync.
    Task SetSlugAsync(PractitionerProfileId profileId, string slug, CancellationToken cancellationToken);
    Task<bool> IsSlugAvailableAsync(PractitionerProfileId profileId, string slug, CancellationToken cancellationToken);

    Task<PractitionerProfileDto> SetBioAsync(PlatformActorId actorId, string? bio, CancellationToken cancellationToken);
    // #2818 — null year clears the practice-start declaration.
    Task<PractitionerProfileDto> SetPracticeSinceAsync(PlatformActorId actorId, int? year, CancellationToken cancellationToken);
    // #5514 — the whole «Соцмережі» category in one commit: a network absent from the dictionary, or
    // present with a blank value, is cleared. Every value is parsed before anything is written, so a
    // batch with one bad row writes none of them.
    Task<PractitionerProfileDto> SetSocialLinksAsync(PlatformActorId actorId, IReadOnlyDictionary<SocialNetwork, string?> links, CancellationToken cancellationToken);
    Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken);
    Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken cancellationToken);
    // #3310 — a null itemRef un-designates the default photo (the drum falls back to its middle tile).
    Task<PractitionerProfileDto> SetDefaultGalleryItemAsync(PlatformActorId actorId, string? itemRef, CancellationToken cancellationToken);
    // #9377, DEC-177 — the whole new order of the gallery; the first photo is the cover.
    Task<PractitionerProfileDto> ReorderGalleryAsync(PlatformActorId actorId, IReadOnlyList<string> itemRefs, CancellationToken cancellationToken);
}

// Each operation resolves its handlers from a fresh DI child scope instead of constructor-injecting
// them, so overlapping calls from a page and its children never share (and race on) the one
// circuit-scoped DbContext — the hazard behind #2453. See ADR-0014, StudioSettingsClient.
// Its own narrow interface rather than another member of IPractitionerClient: nine test fakes implement that one,
// and the detail is read by one screen only (#9311).
public interface IPractitionerDisciplineDetailClient
{
    Task<PractitionerProfileDto> SetDisciplineDetailAsync(
        PlatformActorId actorId, string disciplineName, bool isMain, int? sinceYear, string? credential, CancellationToken cancellationToken);

    Task<PractitionerProfileDto> AddOwnDisciplineAsync(PlatformActorId actorId, string name, string directionKey, CancellationToken cancellationToken);

    Task<PractitionerProfileDto> SetAudiencesAsync(PlatformActorId actorId, IReadOnlyList<string> audienceKeys, CancellationToken cancellationToken);

    // Platform administrators only — the caller enforces it (D49-D7a).
    Task<PractitionerProfileDto> TakeDownOwnDisciplineAsync(PractitionerProfileId profileId, string disciplineName, string reason, CancellationToken cancellationToken);
}

public sealed class PractitionerClient : IPractitionerClient, IPractitionerDisciplineDetailClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PractitionerClient(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetOwnPractitionerProfileHandler>();
        return await handler.HandleAsync(new GetOwnPractitionerProfileQuery(actorId), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PractitionerProfileDto> CreateProfileAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<CreatePractitionerProfileHandler>();
        return await handler.HandleAsync(new CreatePractitionerProfileCommand(actorId, displayName), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PractitionerProfileDto> ActivateProfileAsync(PractitionerProfileId profileId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ActivatePractitionerProfileHandler>();
        return await handler.HandleAsync(new ActivatePractitionerProfileCommand(profileId), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PractitionerProfileDto> SetDisciplinesAsync(PractitionerProfileId profileId, IReadOnlyList<(string Name, string Category)> disciplines, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetPractitionerDisciplinesHandler>();
        return await handler.HandleAsync(new SetPractitionerDisciplinesCommand(profileId, disciplines), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PractitionerProfileDto> SetDisciplineDetailAsync(
        PlatformActorId actorId, string disciplineName, bool isMain, int? sinceYear, string? credential, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetPractitionerDisciplineDetailHandler>();
        return await handler.HandleAsync(
            new SetPractitionerDisciplineDetailCommand(actorId, disciplineName, isMain, sinceYear, credential), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PractitionerProfileDto> AddOwnDisciplineAsync(PlatformActorId actorId, string name, string directionKey, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<AddOwnDisciplineHandler>();
        return await handler.HandleAsync(new AddOwnDisciplineCommand(actorId, name, directionKey), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PractitionerProfileDto> TakeDownOwnDisciplineAsync(PractitionerProfileId profileId, string disciplineName, string reason, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<TakeDownOwnDisciplineHandler>();
        return await handler.HandleAsync(new TakeDownOwnDisciplineCommand(profileId, disciplineName, reason), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PractitionerProfileDto> SetAudiencesAsync(PlatformActorId actorId, IReadOnlyList<string> audienceKeys, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetPractitionerAudiencesHandler>();
        return await handler.HandleAsync(new SetPractitionerAudiencesCommand(actorId, audienceKeys), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PractitionerProfileDto> AddDisciplineAsync(PractitionerProfileId profileId, string name, string category, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<AddDisciplineHandler>();
        return await handler.HandleAsync(new AddDisciplineCommand(profileId, name, category), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PractitionerProfileDto> RemoveDisciplineAsync(PractitionerProfileId profileId, string name, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<RemoveDisciplineHandler>();
        return await handler.HandleAsync(new RemoveDisciplineCommand(profileId, name), cancellationToken).ConfigureAwait(false);
    }

    public IReadOnlyList<DisciplineTaxonomyEntry> GetDisciplineTaxonomy()
    {
        using var scope = _scopeFactory.CreateScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetDisciplineTaxonomyHandler>();
        return handler.Handle();
    }

    public async Task<PublicPractitionerProfileDto?> GetPublicProfileBySlugAsync(string slug, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetPublicProfileBySlugHandler>();
        var profile = await handler.HandleAsync(new GetPublicProfileBySlugQuery(slug), cancellationToken).ConfigureAwait(false);
        if (profile is null)
            return null;

        // #7572 — the followers number of the head of /p. Composed here, in the Web layer, because the
        // Practitioner module cannot reference Relationships; a count only, no names (INV-PRIV-003).
        var counts = await scope.ServiceProvider.GetRequiredService<CountActorFollowersHandler>()
            .HandleAsync(new CountActorFollowersQuery([new PlatformActorId(profile.ActorId)]), cancellationToken)
            .ConfigureAwait(false);
        return profile with { FollowerCount = counts.GetValueOrDefault(profile.ActorId) };
    }

    public async Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetPractitionerLocationHandler>();
        return await handler.HandleAsync(new SetPractitionerLocationCommand(actorId, city), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PractitionerProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetPractitionerDisplayNameHandler>();
        return await handler.HandleAsync(new SetPractitionerDisplayNameCommand(actorId, displayName), cancellationToken).ConfigureAwait(false);
    }

    public async Task SetSlugAsync(PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetSlugHandler>();
        await handler.HandleAsync(new SetSlugCommand(profileId, slug), cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> IsSlugAvailableAsync(PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<IsSlugAvailableHandler>();
        return await handler.HandleAsync(new IsSlugAvailableQuery(slug, profileId), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PractitionerProfileDto> SetBioAsync(PlatformActorId actorId, string? bio, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetPractitionerBioHandler>();
        return await handler.HandleAsync(new SetPractitionerBioCommand(actorId, bio), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PractitionerProfileDto> SetSocialLinksAsync(
        PlatformActorId actorId,
        IReadOnlyDictionary<SocialNetwork, string?> links,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetPractitionerSocialLinksHandler>();
        return await handler.HandleAsync(new SetPractitionerSocialLinksCommand(actorId, links), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PractitionerProfileDto> SetPracticeSinceAsync(PlatformActorId actorId, int? year, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetPractitionerPracticeSinceHandler>();
        return await handler.HandleAsync(new SetPractitionerPracticeSinceCommand(actorId, year), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PractitionerProfileDto> AddGalleryItemAsync(
        PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var uploads = scope.ServiceProvider.GetRequiredService<MediaUploadService>();
        var addGalleryItem = scope.ServiceProvider.GetRequiredService<AddGalleryItemHandler>();

        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        var mediaRef = await uploads.UploadAsync(
            new MediaContent(buffer.ToArray(), contentType),
            MediaScope.ForPlatform(actorId),
            cancellationToken).ConfigureAwait(false);
        return await addGalleryItem.HandleAsync(
            new AddGalleryItemCommand(actorId, mediaRef), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PractitionerProfileDto> RemoveGalleryItemAsync(
        PlatformActorId actorId, string itemRef, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<RemoveGalleryItemHandler>();
        return await handler.HandleAsync(new RemoveGalleryItemCommand(actorId, itemRef), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PractitionerProfileDto> SetDefaultGalleryItemAsync(
        PlatformActorId actorId, string? itemRef, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetDefaultGalleryItemHandler>();
        return await handler.HandleAsync(new SetDefaultGalleryItemCommand(actorId, itemRef), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PractitionerProfileDto> ReorderGalleryAsync(
        PlatformActorId actorId, IReadOnlyList<string> itemRefs, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ReorderGalleryHandler>();
        return await handler.HandleAsync(new ReorderGalleryCommand(actorId, itemRefs), cancellationToken).ConfigureAwait(false);
    }
}
