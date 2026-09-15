// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.ContentHub.Application.Queries;

/// <summary>
/// A published actor-owned content page, reduced to the two values a public URL needs (#3726).
/// </summary>
/// <remarks>
/// The actor is identified by id, not by slug, because a <c>PlatformContentPage</c> carries no slug for
/// its author — the public route <c>/p/{ActorSlug}/pages/{PageSlug}</c> is a join across two modules,
/// resolved the same way the page itself resolves it (Practitioner owns the actor slug). A caller that
/// cannot resolve the actor id to a slug has no URL to emit, which is the correct outcome rather than a
/// guessed one.
/// </remarks>
public sealed record PublishedPlatformContentPageRef(PlatformActorId ActorId, string Slug, DateTimeOffset UpdatedAt);
