// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Shell;

/// <summary>#13842 — the person as their own card says them (boards MeStudent, MeOwner). Facts only; the words are the UI library's.</summary>
public sealed record PersonFacts(
    // Empty while the person has given none: the card asks for it.
    string Name,
    // Stands where the photo would.
    string Initial,
    string? PhotoSrc = null,
    bool Teaches = false,
    string? City = null,
    // The public page, only of an active practitioner profile.
    string? PublicHref = null,
    // A confirmed address only (#12190).
    string? Email = null,
    // The person's own profile, only of one who teaches.
    string? OwnProfileHref = null);

public interface IPersonFactsReader
{
    Task<PersonFacts> ReadAsync(PlatformActorId actor, CancellationToken cancellationToken);
}
