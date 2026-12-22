// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Relationships;

// #6652 — the teacher's personal student invitation. Actor-scoped, not tenant-scoped: a studio-less teacher
// is the case this exists for. The page gate is "is a teacher", checked by the caller; nothing here reads a tenant.
public interface ITeacherStudentInvitationClient
{
    Task<string> InviteAsync(PlatformActorId teacherId, string? name, string? contact, CancellationToken cancellationToken);

    Task<IReadOnlyList<PendingTeacherInvitationDto>> GetPendingAsync(PlatformActorId teacherId, CancellationToken cancellationToken);

    Task RevokeAsync(PlatformActorId teacherId, TeacherStudentInvitationId invitationId, CancellationToken cancellationToken);

    Task<TeacherInvitationLanding> PreviewAsync(string token, CancellationToken cancellationToken);

    Task AcceptAsync(string token, PlatformActorId actorId, CancellationToken cancellationToken);
}

// TeacherName is what the invitee is shown on the sign-in banner; empty when the teacher has no profile name.
public sealed record TeacherInvitationLanding(TeacherInvitationPreviewState State, string TeacherName, string InviteeName, DateTimeOffset? ExpiresAt = null);
