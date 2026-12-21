// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Relationships;

// «Попросити контакти», the ASKER's side (DEC-422, D52-V3, #11042). Relationships knows no tenant, and a ContactRequest is platform-owned, so no tenant filter protects a read or a write by the asker: THIS client is where the right
// to ask is proved, before the handler is ever reached. The asker is derived from the verified principal and the space, never from a parameter a caller composes: a space is the one the viewer owns or administers, a teacher is the viewer.
//
//   a SPACE   — the viewer owns or administers it (ISpaceAuthority, DEC-257) AND the person is a linked client of it that it has not blocked and whose data has not been erased (ITenantWriteBasis);
//   a TEACHER — an open TeacherStudentEdge between them (INV-REL-007: a revoked channel is terminal).
//
// Fail closed: a proof that cannot be read answers «no», for the state as much as for the send, because the state handler has no tenant filter either. Behind Release.Account.SpaceContactSharing (DEC-422 item 9): with it off
// the state reads None and nothing is sent. A refusal to send answers ONE code, relationships.contact_asker_invalid («could not send»), so it reveals neither that the person exists nor why.
public interface IContactAskClient
{
    Task<ContactAskState> GetStateForSpaceAsync(PlatformActorId viewer, TenantId space, PlatformActorId student, CancellationToken cancellationToken);

    Task<ContactAskState> GetStateForTeacherAsync(PlatformActorId teacher, PlatformActorId student, CancellationToken cancellationToken);

    Task<ContactRequestId> SendForSpaceAsync(PlatformActorId viewer, TenantId space, PlatformActorId student, string? reason, CancellationToken cancellationToken);

    Task<ContactRequestId> SendForTeacherAsync(PlatformActorId teacher, PlatformActorId student, string? reason, CancellationToken cancellationToken);
}
