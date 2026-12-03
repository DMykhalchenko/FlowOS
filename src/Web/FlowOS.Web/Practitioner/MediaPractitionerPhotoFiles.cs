// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.Media;
using FlowOS.Modules.Practitioner.Application.Ports;

namespace FlowOS.Web.Practitioner;

// #12080 — a profile's photo files live in the media store, which only this layer reaches. Every rendition of a photo goes; a photo already gone is not an error (both stores delete idempotently).
public sealed class MediaPractitionerPhotoFiles(IMediaStore store) : IPractitionerPhotoFiles
{
    public async Task DeleteAsync(IReadOnlyCollection<MediaRef> photos, CancellationToken cancellationToken)
    {
        foreach (var photo in photos)
            await store.DeleteAsync(photo, cancellationToken).ConfigureAwait(false);
    }
}
