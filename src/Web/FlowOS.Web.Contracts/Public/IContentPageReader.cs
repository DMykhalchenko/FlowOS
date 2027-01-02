// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Public;

/// <summary>A page that a teacher or a space wrote, in one read (#14059), for a screen with no server behind it: the app over the first-party API.</summary>
public interface IContentPageReader
{
    /// <summary>The published page behind the address, or null when the site has none there for this person.</summary>
    Task<WrittenPage?> ReadAsync(ContentPageAddress address, PlatformActorId viewer, CancellationToken cancellationToken);
}
