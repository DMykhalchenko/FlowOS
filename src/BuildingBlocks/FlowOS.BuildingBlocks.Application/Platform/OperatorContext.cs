// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.BuildingBlocks.Application.Platform;

/// <summary>
/// Who is acting on the platform backoffice, and on which request (ADR-0022 §3). A mandatory parameter of
/// every platform-admin query and every audited operator command: code that reads across tenants cannot be
/// written without saying WHO is reading, so an unaudited cross-tenant read is not something a caller can
/// forget to do — it does not compile.
/// </summary>
/// <param name="Actor">The operator's <see cref="PlatformActorId"/> — never a tenant (DEC-011 (only its InstructorAssignment part is DEC-031's)).</param>
/// <param name="CorrelationId">The request's correlation id, so an audit entry joins to the structured log.</param>
public sealed record OperatorContext(PlatformActorId Actor, string? CorrelationId = null);
