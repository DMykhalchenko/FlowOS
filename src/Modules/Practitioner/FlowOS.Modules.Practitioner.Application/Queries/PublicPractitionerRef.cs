// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Practitioner.Application.Queries;

/// <summary>
/// A publicly visible practitioner, reduced to the two values a public URL needs (#3726).
/// </summary>
/// <remarks>
/// The actor id travels with the slug because it is the join key for anything an actor owns elsewhere
/// — a platform content page carries its author's <c>ActorId</c> and no slug, so the URL
/// <c>/p/{ActorSlug}/pages/{PageSlug}</c> cannot be built without both halves.
/// </remarks>
public sealed record PublicPractitionerRef(PlatformActorId ActorId, string Slug);
