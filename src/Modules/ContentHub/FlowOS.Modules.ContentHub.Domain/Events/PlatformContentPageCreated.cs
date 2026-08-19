// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Domain.Events;

public sealed record PlatformContentPageCreated(
    PlatformActorId ActorId,
    ContentPageId PageId,
    Slug Slug,
    string Title,
    DateTimeOffset OccurredAt);
