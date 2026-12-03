// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;

namespace FlowOS.Modules.Practitioner.Application.Ports;

/// <summary>
/// #12080 (owner, 04.12) — the stored files behind a profile's photos. Removing a photo from the profile removes its reference; a deleted account's photos go from storage as well. Deleting a file that is not there
/// is not an error.
/// </summary>
public interface IPractitionerPhotoFiles
{
    Task DeleteAsync(IReadOnlyCollection<MediaRef> photos, CancellationToken cancellationToken);
}
