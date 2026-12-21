// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Scheduling;

// A request to take a class over, as the asked teacher sees it on her sheet (board SubstReq, DEC-255 D21-S3): the class, who asks, how many are booked and the time left to answer.
// The requester is named here, composed from her profile — Scheduling holds only her actor id.
public sealed record SubstitutionRequestForAsked(
    Guid RequestId, SubstitutionStatus Status, SubstitutionScope Scope, string Title, DateTimeOffset StartUtc, DateTimeOffset EndUtc, int Booked, int? Capacity,
    DateTimeOffset ResponseDeadlineUtc, string? RequesterName);

// The host's sheet «Заміна викладача» (board Subst): what Scheduling says about the class and its candidates, with how many are booked — Booking's number, composed here.
public sealed record SubstitutionSheetView(SubstitutionOptionsDto Options, int Booked);

// What «Запросити / Призначити» did: an instructor without an account was put in at once, a teacher was asked and has until the deadline to answer.
public enum SubstitutionOutcome
{
    Assigned,
    Asked,
}

public interface ISubstitutionClient
{
    // The host's side (D21-S1/S2). Every call asks first whether the person owns or administers THAT studio (the account's own answer, never a claim): anyone else reads «not found».
    Task<SubstitutionSheetView?> GetForHostAsync(PlatformActorId actorId, Guid studioTenantId, Guid slotId, CancellationToken cancellationToken);

    // «Запросити» a teacher (a request, nothing changes until she accepts) or «Призначити» an instructor (the leader changes now): the roster entry decides which.
    Task<SubstitutionOutcome> ReplaceAsync(PlatformActorId actorId, Guid studioTenantId, Guid slotId, Guid newLeaderId, SubstitutionScope scope, CancellationToken cancellationToken);

    // «Попросити іншого»: the host withdraws the request still awaited so that another may be asked.
    Task WithdrawAsync(PlatformActorId actorId, Guid studioTenantId, Guid requestId, CancellationToken cancellationToken);

    // The asked teacher's side. Anyone but the person the request names reads «not found»: one answer for a stranger and for a request that is gone.
    Task<SubstitutionRequestForAsked?> GetForAskedAsync(PlatformActorId actorId, Guid studioTenantId, Guid requestId, CancellationToken cancellationToken);

    // «Прийняти»: the class (or the rest of its series) changes leader now. The actor is the session's, never a field; domain refusals arrive as InvalidOperationException codes.
    Task AcceptAsync(PlatformActorId actorId, Guid studioTenantId, Guid requestId, CancellationToken cancellationToken);

    // «Відмовитись»: the class stays with the host in «Потребує дії».
    Task DeclineAsync(PlatformActorId actorId, Guid studioTenantId, Guid requestId, CancellationToken cancellationToken);

    // The leader's own side (D21-S1, #10431, boards EventTeacher / EventTeacherFind). «Знайти заміну»: she tells the space she cannot come; she stays the leader until the host replaces her.
    Task ReportLeaderCannotComeAsync(PlatformActorId actorId, Guid studioTenantId, Guid slotId, CancellationToken cancellationToken);

    // When she told the space, or null: nobody has told it, or the person does not lead the class (one answer for both — a stranger learns nothing).
    Task<DateTimeOffset?> GetLeaderReportAsync(PlatformActorId actorId, Guid studioTenantId, Guid slotId, CancellationToken cancellationToken);
}
