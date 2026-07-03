using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Scheduling;

public interface IPractitionerScheduleClient
{
    Task<IReadOnlyList<PractitionerCalendarDayDto>> GetCalendarAsync(
        IReadOnlyList<TenantId> tenantIds,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ScheduleSlotDto>> GetUnclaimedOpenSlotsAsync(
        TenantId tenantId,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken);

    Task<ScheduleSlotDto> ClaimSlotAsync(
        TenantId tenantId,
        Guid slotId,
        PlatformActorId practitionerActorId,
        CancellationToken cancellationToken);
}

public sealed class PractitionerScheduleClient : IPractitionerScheduleClient
{
    private readonly GetPractitionerCalendarHandler _calendarHandler;
    private readonly GetUnclaimedOpenSlotsHandler _unclaimedSlotsHandler;
    private readonly ClaimSlotHandler _claimHandler;
    private readonly GetCollaborationsByActorHandler _collaborationsHandler;
    private readonly GetPractitionerProfileHandler _profileHandler;

    public PractitionerScheduleClient(
        GetPractitionerCalendarHandler calendarHandler,
        GetUnclaimedOpenSlotsHandler unclaimedSlotsHandler,
        ClaimSlotHandler claimHandler,
        GetCollaborationsByActorHandler collaborationsHandler,
        GetPractitionerProfileHandler profileHandler)
    {
        _calendarHandler = calendarHandler;
        _unclaimedSlotsHandler = unclaimedSlotsHandler;
        _claimHandler = claimHandler;
        _collaborationsHandler = collaborationsHandler;
        _profileHandler = profileHandler;
    }

    public Task<IReadOnlyList<PractitionerCalendarDayDto>> GetCalendarAsync(
        IReadOnlyList<TenantId> tenantIds,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken)
        => _calendarHandler.HandleAsync(new GetPractitionerCalendarQuery(tenantIds, from, to), cancellationToken);

    public Task<IReadOnlyList<ScheduleSlotDto>> GetUnclaimedOpenSlotsAsync(
        TenantId tenantId,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken)
        => _unclaimedSlotsHandler.HandleAsync(new GetUnclaimedOpenSlotsQuery(tenantId, from, to), cancellationToken);

    public async Task<ScheduleSlotDto> ClaimSlotAsync(
        TenantId tenantId,
        Guid slotId,
        PlatformActorId practitionerActorId,
        CancellationToken cancellationToken)
    {
        // Cross-module eligibility check — Scheduling has no reference to Practitioner's StudioCollaboration,
        // so this composition happens at the Web layer, same pattern as PractitionerScheduleClient.GetCalendarAsync's
        // callers (SpacesPage.razor/SchedulePage.razor already resolve Active TenantIds this way before calling in).
        var collaborations = await _collaborationsHandler
            .HandleAsync(new GetCollaborationsByActorQuery(practitionerActorId), cancellationToken)
            .ConfigureAwait(false);

        var collaboration = collaborations.SingleOrDefault(c => c.TenantId == tenantId.Value && c.Status == "Active")
            ?? throw new InvalidOperationException(DomainErrorCodes.StudioCollaboration.NotActive);

        var profile = await _profileHandler
            .HandleAsync(new GetPractitionerProfileQuery(new PractitionerProfileId(collaboration.ProfileId)), cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Practitioner.ProfileNotFound);

        return await _claimHandler.HandleAsync(
            new ClaimSlotCommand(tenantId, new ScheduleSlotId(slotId), practitionerActorId, profile.DisplayName),
            cancellationToken).ConfigureAwait(false);
    }
}
