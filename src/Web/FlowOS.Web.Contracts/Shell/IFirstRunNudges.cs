// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components;

namespace FlowOS.Web.Shell;

// #2876 — seeds a facet's first-run «next step» nudges into the notification centre, once ever. Idempotent and never throws, so a person's first screen is never blocked by onboarding guidance.
public interface IFirstRunNudges
{
    Task EnsureAsync(Guid actorId, AppFacet facet, CancellationToken cancellationToken = default);
}
