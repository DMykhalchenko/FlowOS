// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Practitioner;

// DEC-406 (#10259), boards EventWhereOnlineMeet* and EventOwnerMeet*: what the wizard and the draft need to know about the Google Meet link of a
// class — whether to offer it, the state of the wish for it, and the two things a person may do about a failed one.
public enum MeetLinkState
{
    // No wish: a class with a link of its own, or none was asked for.
    None,
    Pending,
    Failed,
}

public interface IGoogleMeetClient
{
    // Hidden with the release flag off; Unavailable when the person has no usable Google connection; Available otherwise. A database read, no call to Google.
    Task<GoogleMeetChoice> GetChoiceAsync(PlatformActorId actor, CancellationToken cancellationToken);

    // Makes the wish for a Meet link on a class (idempotent); the worker fulfils it.
    Task RequestAsync(TenantId? tenantId, Guid slotId, PlatformActorId instructor, CancellationToken cancellationToken);

    Task<MeetLinkState> GetStateAsync(TenantId? tenantId, Guid slotId, CancellationToken cancellationToken);

    // «Спробувати ще раз» — a failed wish starts again. Only the person the wish was made for may restart it.
    Task RetryAsync(TenantId? tenantId, Guid slotId, PlatformActorId actor, CancellationToken cancellationToken);

    // «Вставити своє» — the wish is dropped (the person gives the link themselves); a missing wish is not an error.
    Task DropAsync(TenantId? tenantId, Guid slotId, PlatformActorId actor, CancellationToken cancellationToken);

    // «Зберегти» of «Вставити своє»: the person's own link goes onto the class through Scheduling's command (the domain validates it), and the wish is dropped.
    Task SetOwnLinkAsync(TenantId? tenantId, Guid slotId, PlatformActorId actor, string link, CancellationToken cancellationToken);
}

// Each operation resolves what it needs from a fresh DI child scope (ADR-0014): the wizard, the draft and the schedule share a circuit.
public sealed class GoogleMeetClient : IGoogleMeetClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IReleaseFlagGate _flags;

    public GoogleMeetClient(IServiceScopeFactory scopeFactory, IReleaseFlagGate flags)
    {
        _scopeFactory = scopeFactory;
        _flags = flags;
    }

    public async Task<GoogleMeetChoice> GetChoiceAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        if (!_flags.IsEnabled(ReleaseFlags.IntegrationsGoogleMeetLink))
            return GoogleMeetChoice.Hidden;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var integrations = scope.ServiceProvider.GetRequiredService<IPractitionerIntegrationRepository>();
        var integration = await integrations.FindAsync(actor, PractitionerIntegrationProvider.GoogleCalendar, cancellationToken).ConfigureAwait(false);
        return integration is { Status: PractitionerIntegrationStatus.Connected or PractitionerIntegrationStatus.Degraded }
            ? GoogleMeetChoice.Available
            : GoogleMeetChoice.Unavailable;
    }

    public async Task RequestAsync(TenantId? tenantId, Guid slotId, PlatformActorId instructor, CancellationToken cancellationToken)
    {
        if (!_flags.IsEnabled(ReleaseFlags.IntegrationsGoogleMeetLink))
            return;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<RequestMeetLinkHandler>();
        await handler.HandleAsync(new RequestMeetLinkCommand(tenantId, slotId, instructor), cancellationToken).ConfigureAwait(false);
    }

    public async Task<MeetLinkState> GetStateAsync(TenantId? tenantId, Guid slotId, CancellationToken cancellationToken)
    {
        if (!_flags.IsEnabled(ReleaseFlags.IntegrationsGoogleMeetLink))
            return MeetLinkState.None;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var requests = scope.ServiceProvider.GetRequiredService<IMeetLinkRequestRepository>();
        var request = await requests.FindBySessionAsync(tenantId, slotId, cancellationToken).ConfigureAwait(false);
        return request?.State switch
        {
            MeetLinkRequestState.Pending => MeetLinkState.Pending,
            MeetLinkRequestState.Failed => MeetLinkState.Failed,
            _ => MeetLinkState.None,
        };
    }

    public async Task RetryAsync(TenantId? tenantId, Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var requests = scope.ServiceProvider.GetRequiredService<IMeetLinkRequestRepository>();
        var request = await requests.FindBySessionAsync(tenantId, slotId, cancellationToken).ConfigureAwait(false);

        // The same answer for «no such wish» and «not yours».
        if (request is null || request.PractitionerActorId != actor)
            throw new InvalidOperationException("meet_link_request.not_found");

        var handler = scope.ServiceProvider.GetRequiredService<RetryMeetLinkHandler>();
        await handler.HandleAsync(new RetryMeetLinkCommand(tenantId, slotId), cancellationToken).ConfigureAwait(false);
    }

    public async Task SetOwnLinkAsync(TenantId? tenantId, Guid slotId, PlatformActorId actor, string link, CancellationToken cancellationToken)
    {
        await using (var scope = _scopeFactory.CreateAsyncScope())
        {
            var handler = scope.ServiceProvider.GetRequiredService<SetSlotMeetingLinkHandler>();
            await handler.HandleAsync(new SetSlotMeetingLinkCommand(tenantId, new ScheduleSlotId(slotId), link, actor), cancellationToken).ConfigureAwait(false);
        }

        await DropAsync(tenantId, slotId, actor, cancellationToken).ConfigureAwait(false);
    }

    public async Task DropAsync(TenantId? tenantId, Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var requests = scope.ServiceProvider.GetRequiredService<IMeetLinkRequestRepository>();
        var request = await requests.FindBySessionAsync(tenantId, slotId, cancellationToken).ConfigureAwait(false);
        if (request is null || request.PractitionerActorId != actor)
            return;

        await requests.RemoveAsync(request, cancellationToken).ConfigureAwait(false);
        await requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
