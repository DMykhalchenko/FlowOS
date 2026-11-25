// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Admin;
using FlowOS.Web.Practitioner;

namespace FlowOS.Web.Components.Shared;

/// <summary>
/// The two galleries the <see cref="GalleryEditor"/> edits, each as the four writes it asks for. They sit here and not in the hosts' markup so that the one place that catches what the domain
/// refuses is the editor (every write goes through it), and a host is only the head and the keys.
/// </summary>
public static class GalleryEditorSources
{
    /// <summary>A practitioner's gallery. An actor that cannot be resolved is a failure of ours, said by the editor with its code, never a silent return.</summary>
    public static GalleryEditorSource ForPractitioner(IPractitionerClient practitioners, ICoverFocusClient coverFocus, Func<Task<PlatformActorId?>> actor)
    {
        async Task<PlatformActorId> Require()
            => await actor().ConfigureAwait(false) ?? throw new UnauthorizedAccessException("The actor id could not be resolved from claims.");

        return new GalleryEditorSource(
            AddAsync: async (contentType, content, length, token) =>
                (await practitioners.AddGalleryItemAsync(await Require(), contentType, content, length, token)).GalleryRefs,
            RemoveAsync: async (galleryRef, token) =>
                (await practitioners.RemoveGalleryItemAsync(await Require(), galleryRef, token)).GalleryRefs,
            ReorderAsync: async (order, token) =>
                (await practitioners.ReorderGalleryAsync(await Require(), order, token)).GalleryRefs,
            SetCoverFocusAsync: async (x, y, token) =>
                await coverFocus.SetPractitionerCoverFocusAsync(await Require(), x, y, token));
    }

    /// <summary>A space's gallery. <paramref name="changed"/> hears every write with what the server now holds, so the page behind stays true.</summary>
    public static GalleryEditorSource ForSpace(IStudioSettingsClient settings, ICoverFocusClient coverFocus, TenantId tenant, Func<StudioSettingsDto, Task> changed)
    {
        async Task<IReadOnlyList<string>> Raise(StudioSettingsDto dto)
        {
            await changed(dto);
            return dto.GalleryRefs?.ToList() ?? [];
        }

        return new GalleryEditorSource(
            AddAsync: async (contentType, content, length, token) => await Raise(await settings.AddGalleryItemAsync(tenant, contentType, content, length, token)),
            RemoveAsync: async (galleryRef, token) => await Raise(await settings.RemoveGalleryItemAsync(tenant, galleryRef, token)),
            ReorderAsync: async (order, token) => await Raise(await settings.ReorderGalleryAsync(tenant, order, token)),
            SetCoverFocusAsync: (x, y, token) => coverFocus.SetSpaceCoverFocusAsync(tenant, x, y, token));
    }
}
