// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Platform;
using FlowOS.Web.SEO;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Practitioner;

/// <summary>The teacher's own visibility (D52-V2a, #9982): the six-item checklist, and «Нові записи · 4 тижні» on their classes by the channel of the person's first touch.</summary>
/// <param name="NewBookings">Null when it could not be read: the line is then not drawn, never a zero.</param>
public sealed record TeacherVisibility(TeacherVisibilityChecklist Checklist, FirstTouchSources? NewBookings);

public interface ITeacherVisibilityClient
{
    /// <summary>Null when the person has no teacher profile or the checklist could not be read. Its own scope (ADR-0014).</summary>
    Task<TeacherVisibility?> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}
