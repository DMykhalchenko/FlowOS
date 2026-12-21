// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Relationships;

// D52-X63c (#12156) — the host's side of «Шукаю» kind 2: a space's request for a teacher. Every handler refuses anyone but the space's
// owner or an administrator (relationships.teacher_seek_forbidden); this client adds no check of its own.
public interface ISpaceTeacherSeekClient
{
    Task<IReadOnlyList<TeacherSeekRequestDto>> GetOpenAsync(PlatformActorId actor, TenantId space, CancellationToken cancellationToken);

    Task<TeacherSeekRequestId> PublishAsync(
        PlatformActorId actor, TenantId space, string discipline, SeekWhen when, SessionFormat format, TeacherSeekArrangement arrangement,
        int? demandCount, CancellationToken cancellationToken);

    Task ChangeAsync(
        PlatformActorId actor, TenantId space, TeacherSeekRequestId request, SeekWhen when, SessionFormat format, TeacherSeekArrangement arrangement,
        int? demandCount, CancellationToken cancellationToken);

    Task RenewAsync(PlatformActorId actor, TenantId space, TeacherSeekRequestId request, CancellationToken cancellationToken);

    Task WithdrawAsync(PlatformActorId actor, TenantId space, TeacherSeekRequestId request, CancellationToken cancellationToken);
}
