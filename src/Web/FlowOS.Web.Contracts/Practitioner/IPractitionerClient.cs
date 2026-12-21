// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;

using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Application.Queries;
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
    // #9377, DEC-177 — the whole new order of the gallery; the first photo is the cover.
    Task<PractitionerProfileDto> ReorderGalleryAsync(PlatformActorId actorId, IReadOnlyList<string> itemRefs, CancellationToken cancellationToken);
}
