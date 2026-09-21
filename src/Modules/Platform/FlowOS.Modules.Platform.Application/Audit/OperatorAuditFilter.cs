// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Audit;

namespace FlowOS.Modules.Platform.Application.Audit;

// The audit log's filters (#5971 Query scope: actor, action, subject, studio, period). Every member is
// optional; an all-null filter is "everything".
public sealed record OperatorAuditFilter(
    PlatformActorId? Actor = null,
    string? Action = null,
    OperatorAuditSubjectKind? SubjectKind = null,
    Guid? SubjectId = null,
    Guid? StudioId = null,
    DateTimeOffset? FromUtc = null,
    DateTimeOffset? ToUtc = null);
