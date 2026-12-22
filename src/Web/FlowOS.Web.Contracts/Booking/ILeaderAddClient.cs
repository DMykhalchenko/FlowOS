// SPDX-License-Identifier: Apache-2.0
using ClientOrigin = FlowOS.Modules.CRM.Domain.ValueObjects.ClientOrigin;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.People;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Booking;

// D52-E10 (#9904) — the leader of a class held in a space where they are NOT the host adds people to it from their OWN list («Мої учні») or
// by name and phone («За телефоном»). The caller is checked here, on the server: the control being hidden is not the gate (#9891).
//
// The leader never sees the space's client base. This client reads the leader's own people (IPeopleClient teacher lens), marks which of them
// are already on the class, and books through the same door the host's «Додати запис» uses (IBookingAdminClient.CreateBookingAsync): the person
// becomes — or is found as — a client of the CLASS's space, so price, payment and membership follow the space's rules. The space's CRM is
// touched only to resolve or create the one client being booked, and nothing of it is returned.
public sealed record LeaderAddStudent(Guid ActorId, string Name, string? AvatarUrl, int ActCount, DateTimeOffset? Since, bool AlreadyBooked);

// RefusalCode: set when the caller may not add at all (and Students is then empty) — the key shows the reason.
public sealed record LeaderAddOptions(string? RefusalCode, string SpaceName = "", int SeatsLeft = 0, IReadOnlyList<LeaderAddStudent>? Students = null, bool PhoneAllowed = true)
{
    public IReadOnlyList<LeaderAddStudent> StudentList => Students ?? [];

    public static LeaderAddOptions Refused(string code) => new(code);
}

// One line per person asked for. ErrorCode is a domain error code (DomainErrorLocalizer) when Added is false.
public sealed record LeaderAddLine(Guid? ActorId, string Name, bool Added, bool AlreadyBooked = false, string? ErrorCode = null);

public sealed record LeaderAddResult(string? RefusalCode, IReadOnlyList<LeaderAddLine> Lines)
{
    public static LeaderAddResult Refused(string code) => new(code, []);

    public int AddedCount => Lines.Count(l => l.Added);
}

public interface ILeaderAddClient
{
    // Why the caller may not add right now, or null when they may. Cheap enough for the dock key to ask on load, so a refusal is a reason, not an absent key.
    Task<string?> GetRefusalAsync(Guid slotId, PlatformActorId caller, CancellationToken cancellationToken);

    Task<LeaderAddOptions> GetOptionsAsync(Guid slotId, PlatformActorId caller, string? search, CancellationToken cancellationToken);

    Task<LeaderAddResult> AddStudentsAsync(Guid slotId, PlatformActorId caller, IReadOnlyCollection<Guid> studentActorIds, CancellationToken cancellationToken);

    Task<LeaderAddResult> AddByPhoneAsync(Guid slotId, PlatformActorId caller, string? name, string? phone, CancellationToken cancellationToken);

    // #13334 — the person who asked for a session, booked on the class that answers their request: the one person the leader may add without having them in the
    // list of their own people, because the request names them. Refused unless the request is the caller's and names exactly this person.
    Task<LeaderAddLine> AddRequesterAsync(Guid slotId, PlatformActorId caller, Guid requestId, PlatformActorId student, CancellationToken cancellationToken);
}
