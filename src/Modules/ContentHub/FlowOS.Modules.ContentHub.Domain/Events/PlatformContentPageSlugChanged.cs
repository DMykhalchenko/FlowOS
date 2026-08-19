// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Domain.Events;

public sealed record PlatformContentPageSlugChanged(
    PlatformActorId ActorId,
    ContentPageId PageId,
    Slug OldSlug,
    Slug NewSlug,
    DateTimeOffset OccurredAt);
