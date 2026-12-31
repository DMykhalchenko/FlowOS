// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Relationships;

// #6667 — who a student may address a session proposal to from the calendar: the practitioners they follow.
/// <param name="PhotoUrl">The address of the photo; only «Викладачі» reads it (#13923).</param>
public sealed record FollowedPractitionerRow(PlatformActorId ActorId, string DisplayName, string? Slug = null, IReadOnlyList<string>? Disciplines = null, string? PhotoUrl = null);

public interface IFollowedPractitionersClient
{
    // Followed actors that have a practitioner profile, by display name. A followed actor without one (a
    // studio-side person, a bare student) is not addressable by a session-interest request and is dropped.
    Task<IReadOnlyList<FollowedPractitionerRow>> GetAsync(PlatformActorId student, CancellationToken cancellationToken);
}
