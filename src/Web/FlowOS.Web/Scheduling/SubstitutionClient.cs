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

// Resolves its collaborators from a fresh DI child scope per call, so overlapping reads of a page and its children never share the circuit's DbContext (ADR-0014, #2453).
public sealed class SubstitutionClient : ISubstitutionClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SubstitutionClient> _logger;

    public SubstitutionClient(IServiceScopeFactory scopeFactory, ILogger<SubstitutionClient> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task<SubstitutionRequestForAsked?> GetForAskedAsync(PlatformActorId actorId, Guid studioTenantId, Guid requestId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var tenant = new TenantId(studioTenantId);

        var request = await sp.GetRequiredService<ISubstitutionRequestRepository>()
            .FindAsync(tenant, new SubstitutionRequestId(requestId), cancellationToken).ConfigureAwait(false);
        if (request is null || request.RequestedActorId != actorId)
            return null;

        var slot = await sp.GetRequiredService<IScheduleSlotRepository>().FindAsync(request.SlotId, tenant, cancellationToken).ConfigureAwait(false);
        if (slot is not { TimeRange: { } range })
            return null;

        var booked = await sp.GetRequiredService<ISlotBookedCountReader>().CountAsync(request.SlotId, cancellationToken).ConfigureAwait(false);

        string? requesterName = null;
        try
        {
            requesterName = (await sp.GetRequiredService<IPractitionerClient>()
                .GetOwnProfileAsync(request.RequestedByActorId, cancellationToken).ConfigureAwait(false))?.DisplayName;
        }
        catch (Exception ex)
        {
            // The name is a courtesy; the request is answerable without it.
            _logger.LogWarning(ex, "Reading the requester's name for substitution request {RequestId} failed", requestId);
        }

        return new SubstitutionRequestForAsked(
            request.Id.Value, request.Status, request.Scope, slot.Title, range.StartUtc, range.EndUtc, booked, slot.Capacity, request.ResponseDeadlineUtc, requesterName);
    }

    public async Task<SubstitutionSheetView?> GetForHostAsync(PlatformActorId actorId, Guid studioTenantId, Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var tenant = new TenantId(studioTenantId);
        if (!await sp.GetRequiredService<ISpaceAuthority>().IsOwnerOrAdminAsync(actorId, tenant, cancellationToken).ConfigureAwait(false))
            return null;

        var options = await sp.GetRequiredService<GetSubstitutionOptionsHandler>()
            .HandleAsync(new GetSubstitutionOptionsQuery(tenant, new ScheduleSlotId(slotId), actorId), cancellationToken).ConfigureAwait(false);
        if (options is null)
            return null;

        var booked = await sp.GetRequiredService<ISlotBookedCountReader>().CountAsync(options.SlotId, cancellationToken).ConfigureAwait(false);
        return new SubstitutionSheetView(options, booked);
    }

    public async Task<SubstitutionOutcome> ReplaceAsync(
        PlatformActorId actorId, Guid studioTenantId, Guid slotId, Guid newLeaderId, SubstitutionScope scope, CancellationToken cancellationToken)
    {
        await using var scope2 = _scopeFactory.CreateAsyncScope();
        var sp = scope2.ServiceProvider;
        var tenant = new TenantId(studioTenantId);
        if (!await sp.GetRequiredService<ISpaceAuthority>().IsOwnerOrAdminAsync(actorId, tenant, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException("schedule.slot_not_found");

        var instructor = await sp.GetRequiredService<IStudioInstructorRepository>()
            .FindAsync(new StudioInstructorId(newLeaderId), tenant, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("scheduling.instructor_not_found");

        // An instructor without an account, or the host putting themselves in (#12607), is assigned at once; any other teacher is asked.
        if (instructor.LinkedActorId is null || instructor.LinkedActorId == actorId)
        {
            await sp.GetRequiredService<ReplaceLeaderHandler>().HandleAsync(
                new ReplaceLeaderCommand(tenant, new ScheduleSlotId(slotId), instructor.Id, scope, actorId), cancellationToken).ConfigureAwait(false);
            return SubstitutionOutcome.Assigned;
        }

        await sp.GetRequiredService<RequestSubstitutionHandler>().HandleAsync(
            new RequestSubstitutionCommand(tenant, new ScheduleSlotId(slotId), instructor.Id, scope, actorId), cancellationToken).ConfigureAwait(false);
        return SubstitutionOutcome.Asked;
    }

    public async Task ReportLeaderCannotComeAsync(PlatformActorId actorId, Guid studioTenantId, Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ReportLeaderCannotComeHandler>().HandleAsync(
            new ReportLeaderCannotComeCommand(new TenantId(studioTenantId), new ScheduleSlotId(slotId), actorId), cancellationToken).ConfigureAwait(false);
    }

    public async Task<DateTimeOffset?> GetLeaderReportAsync(PlatformActorId actorId, Guid studioTenantId, Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var tenant = new TenantId(studioTenantId);

        var slot = await sp.GetRequiredService<IScheduleSlotRepository>().FindAsync(new ScheduleSlotId(slotId), tenant, cancellationToken).ConfigureAwait(false);
        if (slot?.LeaderCannotComeAtUtc is not { } reportedAt)
            return null;

        var mine = await sp.GetRequiredService<IStudioInstructorRepository>().GetByLinkedActorIdsAsync([actorId], cancellationToken).ConfigureAwait(false);
        var me = mine.FirstOrDefault(i => i.TenantId == tenant);
        return me is not null && (slot.InstructorId == me.Id || slot.Parts.Any(p => p.LeaderId == me.Id)) ? reportedAt : null;
    }

    public async Task WithdrawAsync(PlatformActorId actorId, Guid studioTenantId, Guid requestId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenant = new TenantId(studioTenantId);
        if (!await scope.ServiceProvider.GetRequiredService<ISpaceAuthority>().IsOwnerOrAdminAsync(actorId, tenant, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException("substitution.not_found");

        await scope.ServiceProvider.GetRequiredService<CancelSubstitutionHandler>().HandleAsync(
            new CancelSubstitutionCommand(tenant, new SubstitutionRequestId(requestId), actorId), cancellationToken).ConfigureAwait(false);
    }

    public async Task AcceptAsync(PlatformActorId actorId, Guid studioTenantId, Guid requestId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AcceptSubstitutionHandler>().HandleAsync(
            new AcceptSubstitutionCommand(new TenantId(studioTenantId), new SubstitutionRequestId(requestId), actorId), cancellationToken).ConfigureAwait(false);
    }

    public async Task DeclineAsync(PlatformActorId actorId, Guid studioTenantId, Guid requestId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DeclineSubstitutionHandler>().HandleAsync(
            new DeclineSubstitutionCommand(new TenantId(studioTenantId), new SubstitutionRequestId(requestId), actorId), cancellationToken).ConfigureAwait(false);
    }
}
