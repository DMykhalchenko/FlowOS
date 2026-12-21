// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

using System.Security.Claims;

namespace FlowOS.Web.Profile;

/// <summary>Reads a student's profile checklist (D52-P11): what «Меню» counts on the role card and the sheet lists.</summary>
public interface IStudentProfileChecklistClient
{
    /// <summary>Null when it could not be read: the caller then draws no counter, never «0 з 5».</summary>
    Task<StudentProfileChecklist?> GetAsync(ClaimsPrincipal user, PlatformActorId actorId, CancellationToken cancellationToken);
}
