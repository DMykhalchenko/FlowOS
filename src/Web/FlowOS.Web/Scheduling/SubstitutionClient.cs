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
