// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.People;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Web.Booking;

// #11577 layer 1 (D52-X43, board EventOwnerSolo) — «+ Додати» of the teacher whose class has NO studio. She is the host, so nobody else may add to it, and the people she can add are HER OWN students
// (the teacher lens of IPeopleClient), never a space's client base: there is none. A booking of such a class carries no tenant and no CRM client — its subject is the person — so the booking goes through
// ActorSlotBooker, the one door of the actor route, with the student as the participant. The caller is checked here, on the server: the control being hidden is not the gate (#9891).
// LeaderAddClient hands the studio-less class to this client, so the sheet that draws «Мої учні» is the same one; there is no phone door (a person with no account is a later layer).
public interface IOwnClassAddClient
{
    Task<string?> GetRefusalAsync(Guid slotId, PlatformActorId caller, CancellationToken cancellationToken);

    Task<LeaderAddOptions> GetOptionsAsync(Guid slotId, PlatformActorId caller, string? search, CancellationToken cancellationToken);

    Task<LeaderAddResult> AddStudentsAsync(Guid slotId, PlatformActorId caller, IReadOnlyCollection<Guid> studentActorIds, CancellationToken cancellationToken);
}

public sealed class OwnClassAddClient : IOwnClassAddClient
{
    // The teacher's list is read whole and filtered here by name, as LeaderAddClient does.
    private const int StudentWindow = 500;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _clock;
    private readonly ILogger<OwnClassAddClient> _logger;

    public OwnClassAddClient(IServiceScopeFactory scopeFactory, TimeProvider clock, ILogger<OwnClassAddClient> logger)
    {
        _scopeFactory = scopeFactory;
        _clock = clock;
        _logger = logger;
    }

    public async Task<string?> GetRefusalAsync(Guid slotId, PlatformActorId caller, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return (await CheckAsync(scope.ServiceProvider, slotId, caller, cancellationToken).ConfigureAwait(false)).Refusal;
    }

    public async Task<LeaderAddOptions> GetOptionsAsync(Guid slotId, PlatformActorId caller, string? search, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var check = await CheckAsync(sp, slotId, caller, cancellationToken).ConfigureAwait(false);
        if (check.Refusal is { } refusal)
            return LeaderAddOptions.Refused(refusal);

        var own = await OwnStudentsAsync(sp, caller, cancellationToken).ConfigureAwait(false);
        var term = search?.Trim();
        var students = own.Values
            .Where(r => string.IsNullOrEmpty(term) || r.DisplayName.Contains(term, StringComparison.CurrentCultureIgnoreCase))
            .OrderBy(r => r.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .Select(r => new LeaderAddStudent(r.ActorId.Value, r.DisplayName, r.AvatarUrl, r.ActCount, r.Since, check.Booked.Contains(r.ActorId.Value)))
            .ToList();

        return new LeaderAddOptions(null, string.Empty, check.SeatsLeft, students, PhoneAllowed: false);
    }

    public async Task<LeaderAddResult> AddStudentsAsync(
        Guid slotId, PlatformActorId caller, IReadOnlyCollection<Guid> studentActorIds, CancellationToken cancellationToken)
    {
        if (studentActorIds.Count == 0)
            return LeaderAddResult.Refused(DomainErrorCodes.LeaderAdd.NothingChosen);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var check = await CheckAsync(sp, slotId, caller, cancellationToken).ConfigureAwait(false);
        if (check.Refusal is { } refusal)
            return LeaderAddResult.Refused(refusal);

        var own = await OwnStudentsAsync(sp, caller, cancellationToken).ConfigureAwait(false);
        var booker = sp.GetRequiredService<ActorSlotBooker>();
        var lines = new List<LeaderAddLine>();
        foreach (var id in studentActorIds.Distinct())
        {
            // The server never books someone the teacher could not have picked from her own list.
            if (!own.TryGetValue(id, out var row))
            {
                lines.Add(new LeaderAddLine(id, string.Empty, false, ErrorCode: DomainErrorCodes.LeaderAdd.StudentNotInList));
                continue;
            }

            if (check.Booked.Contains(id))
            {
                lines.Add(new LeaderAddLine(id, row.DisplayName, false, AlreadyBooked: true, ErrorCode: DomainErrorCodes.Booking.DuplicateActiveBooking));
                continue;
            }

            try
            {
                await booker.BookAsync(check.Slot!, new PlatformActorId(id), bookerIsSlotInstructor: false, cancellationToken).ConfigureAwait(false);
                lines.Add(new LeaderAddLine(id, row.DisplayName, true));
            }
            catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Booking.DuplicateActiveBooking)
            {
                lines.Add(new LeaderAddLine(id, row.DisplayName, false, AlreadyBooked: true, ErrorCode: ex.Message));
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                _logger.LogInformation("Own-class add for slot {SlotId} refused: {Code}", slotId, ex.Message);
                lines.Add(new LeaderAddLine(id, row.DisplayName, false, ErrorCode: ex.Message));
            }
        }

        return new LeaderAddResult(null, lines);
    }

    private readonly record struct Check(string? Refusal, ScheduleSlot? Slot = null, int SeatsLeft = 0, IReadOnlySet<Guid>? BookedSet = null)
    {
        public IReadOnlySet<Guid> Booked => BookedSet ?? new HashSet<Guid>();
    }

    // Who may add: the practitioner who OWNS a class that has no studio, before it starts, neither a draft nor cancelled, with a seat left. Every other caller gets the answer of a class that does not
    // exist, so it never confirms the class is there.
    private async Task<Check> CheckAsync(IServiceProvider sp, Guid slotId, PlatformActorId caller, CancellationToken cancellationToken)
    {
        var slot = await sp.GetRequiredService<IScheduleSlotRepository>().FindByIdAsync(new ScheduleSlotId(slotId), cancellationToken).ConfigureAwait(false);
        if (slot is null || slot.TenantId is not null || slot.Owner.Kind != SlotOwnerKind.Practitioner || slot.Owner.Id != caller.Value)
            return new Check(DomainErrorCodes.LeaderAdd.NotLeader);

        if (slot.Status == ScheduleSlotStatus.Cancelled)
            return new Check(DomainErrorCodes.LeaderAdd.ClassCancelled);
        if (slot.Status == ScheduleSlotStatus.Draft)
            return new Check(DomainErrorCodes.LeaderAdd.NotLeader);
        if (_clock.GetUtcNow() >= slot.ScheduledRange.StartUtc)
            return new Check(DomainErrorCodes.LeaderAdd.ClassStarted);

        var entries = await sp.GetRequiredService<GetVenuelessClassRosterHandler>()
            .HandleAsync(new GetVenuelessClassRosterQuery(new BookingSlotId(slotId)), cancellationToken).ConfigureAwait(false);
        var booked = entries.Select(e => e.ParticipantActorId).ToHashSet();
        // The seat rule of the door that books (CreateVenuelessBookingHandler): a confirmed booking or an open invitation holds a seat, and for a hybrid class only the hall's — an online attendee takes none.
        var repository = sp.GetRequiredService<IBookingRepository>();
        var slotKey = new BookingSlotId(slotId);
        var confirmed = slot.Format == ClassFormat.Hybrid
            ? await repository.CountConfirmedInPersonForSlotsAsync([slotKey], cancellationToken).ConfigureAwait(false)
            : await repository.CountConfirmedForSlotsAsync([slotKey], cancellationToken).ConfigureAwait(false);
        var held = await repository.CountHeldInvitationsForSlotsAsync([slotKey], _clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        var taken = confirmed.GetValueOrDefault(slotKey) + held.GetValueOrDefault(slotKey);
        var seatsLeft = Math.Max(0, (slot.Capacity ?? 0) - taken);
        return seatsLeft == 0
            ? new Check(DomainErrorCodes.Booking.ClassIsFull, slot, 0, booked)
            : new Check(null, slot, seatsLeft, booked);
    }

    // Her own people are the two relations the teacher lens keeps: clients she added, and students — the people who booked one of her classes and so hold a teacher–student edge with her (found live as
    // vstand.solo: a person who had booked her class was a «student», not a «client», and the list that read only clients said «nobody»). One person may be both, so the two reads are merged by actor.
    private static async Task<Dictionary<Guid, PersonRowDto>> OwnStudentsAsync(IServiceProvider sp, PlatformActorId caller, CancellationToken cancellationToken)
    {
        var people = sp.GetRequiredService<IPeopleClient>();
        var own = new Dictionary<Guid, PersonRowDto>();
        foreach (var relation in new[] { PeopleRelationFilter.Clients, PeopleRelationFilter.Students })
        {
            var page = await people.GetTeacherPeopleAsync(caller, new PeopleQuery(relation, PeopleStateFilter.All, 0, StudentWindow), cancellationToken).ConfigureAwait(false);
            foreach (var row in page.Rows.Where(r => !r.IsHidden && !r.IsBlocked && r.ActorId != caller))
                own.TryAdd(row.ActorId.Value, row);
        }

        return own;
    }
}
