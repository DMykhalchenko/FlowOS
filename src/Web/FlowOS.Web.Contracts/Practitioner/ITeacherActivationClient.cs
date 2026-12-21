// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Practitioner;

// #8497 — what the BecomeTeacher sheet asks while it is open. Kept apart from IPractitionerClient: that
// interface has a hand-written fake in a dozen component tests, and this question belongs to one sheet.
public interface ITeacherActivationClient
{
    Task<TeacherSlugCheck> CheckSlugAsync(PlatformActorId actorId, string slug, string city, CancellationToken cancellationToken);
}
