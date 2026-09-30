// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Queries;

public sealed record PendingTeacherInvitationDto(
    TeacherStudentInvitationId Id,
    string InviteeName,
    string Contact,
    TeacherInvitationToken Token,
    DateTimeOffset ExpiresAt);
