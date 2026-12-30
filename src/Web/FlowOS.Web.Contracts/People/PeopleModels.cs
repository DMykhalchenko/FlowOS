// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.People;

// «Люди» (#6950, DEC-162) — a viewer-seat read model composed in the Web layer. These are not domain types:
// there is no aggregate behind a row, only the relationship facts the owning aggregates already hold.

// The relation filter. A person can stand in several relations to the same teacher at once.
public enum PeopleRelationFilter
{
    Clients,
    Students,
    Followers,
    // Student lens: teachers who hold channel-right on the viewer's edge. Appended — nothing persists this enum.
    Teachers,
}

// The state filter. «Приховані» and «Заблоковані» each name a set of their own, so while one is chosen
// the relation filter is not applied (a blocked actor who severed their follow is still findable).
public enum PeopleStateFilter
{
    All,
    Hidden,
    Blocked,
}

[Flags]
public enum PersonRelation
{
    None = 0,
    Client = 1,
    Student = 2,
    Follower = 4,
    // Student lens only: a teacher whose edge to the viewer still has channel-right.
    TeacherWithChannel = 8,
}

// What a row's menu can offer. The server decides which of these a row has (PersonRowDto.Actions); the
// menu draws only that set, so an action that does not apply is absent rather than disabled.
public enum PersonAction
{
    Hide,
    Show,
    BlockFollower,
    UnblockFollower,
    SeverStudent,
    // Student lens: the one-way close of a teacher's channel-right. No restore exists.
    RevokeChannel,
    // Space lens: the host stops / resumes working with a CRM client. Appended — nothing persists this enum.
    Deactivate,
    Activate,
    // Space lens: block a CRM client / lift that block (#7057). Distinct from BlockFollower (PEOPLE-005).
    BlockClient,
    UnblockClient,
}

// Which seat the list is read from: a teacher sees their clients, students and followers; a student sees the
// teachers who hold channel-right on their edge and their own followers. Never mixed (PEOPLE-001).
public enum PeopleLens
{
    Teacher,
    // Keyed by the active TenantId, never by a person (PEOPLE-001): the studio's CRM clients and a follower count.
    Space,
}

public sealed record PeopleQuery(PeopleRelationFilter Relation, PeopleStateFilter State, int Skip, int Take);

public sealed record PeopleCountsDto(int Clients, int Students, int Followers, int Hidden, int Blocked, int Teachers = 0);

// PEOPLE-002: no contact data here. DisplayName is empty when the person has no name from their own source
// (the body then falls back to «N контактів від …» for a chain client, or «Невідомо»).
public sealed record PersonRowDto(
    PlatformActorId ActorId,
    string DisplayName,
    string? AvatarUrl,
    PersonRelation Relations,
    bool IsHidden,
    bool IsBlocked,
    bool ChannelOpen,
    DateTimeOffset? Since,
    DateTimeOffset? LastActAt,
    int ActCount,
    IReadOnlyList<PersonAction> Actions,
    // Space lens only: a CRM client is keyed by its own id, because a walk-in has no platform actor (ActorId is
    // then default and IsUnlinked is true).
    Guid? ClientId = null,
    bool IsInactive = false,
    bool IsUnlinked = false,
    // Space lens only (#7058): the membership the client would draw on today, as «план» and its last valid day.
    string? MembershipPlan = null,
    DateOnly? MembershipUntil = null,
    // Teacher lens only (#7488, #7489, D27-T2/T3): where the person's latest class with the teacher was, read at display by the occurrence reference, and the name of that
    // place when it has one (the studio, or the hall the teacher rents). Null when the class could not be read.
    PersonSource? Source = null,
    string? PlaceName = null,
    // Teacher lens only (#7489, D27-T6): the progress of the person in the teacher's OWN active learning plan — required steps done of all. Null when they are in none.
    PlanProgress? Plan = null,
    // Teacher lens only (#7489, PEOPLE-005): the person shared a contact with THIS teacher under DEC-153/DEC-283 and the channel is open. An open channel without a shared contact is not it. The value never rides on the row (PEOPLE-002).
    bool ContactShared = false,
    // Teacher lens only (#7489, PEOPLE-006): the teacher holds an unpaid order of this person for a class the teacher owns (DEC-276 G2) — never a studio's class (G1).
    bool AwaitingPayment = false)
{
    // What the list and its busy-set identify a row by.
    public Guid Key => ClientId ?? ActorId.Value;
}

// Title: the plan's own name, read for the card's «Навчання» line (board MyStudentCard); null when the plan could not be read.
public readonly record struct PlanProgress(int Done, int Total, string? Title = null, Guid? PlanId = null);

// D27-T2: the sources of a person in «Мої учні». The invitation is not here — a pending one is not listed, and an accepted one is a student like any other.
public enum PersonSource
{
    InPerson = 0,
    Online = 1,
    Rental = 2,
    Studio = 3,
}

// D52-X82 (board MyStudentsBooked, #12666): a person with a confirmed seat in a class of the teacher's own that has not been marked yet. They are a «клієнт» until the teacher marks them «був» — then the
// attendance makes them a student and this row goes; «не був» with no other seat in an open class takes it away as well. Nothing but what the booking and the class already hold.
public sealed record BookedPersonDto(PlatformActorId ActorId, string DisplayName, string? AvatarUrl, Guid SlotId, string ClassTitle, DateTimeOffset StartUtc);

public sealed record PeoplePageDto(IReadOnlyList<PersonRowDto> Rows, int Total, PeopleCountsDto Counts);

// Board DeskMyStudents, «Оплати вам»: the last payment a student made to this teacher.
public sealed record StudentLastPayment(long Kopecks, DateTimeOffset AtUtc);

// Board MyStudentVisits (#13592): one class of the teacher's own that this student had a seat in, and how it went.
// D27-T3 (board DeskMyStudents, «У студіях», #13594): a studio that is somebody else's where the teacher leads classes. PerWeek is the rhythm of their classes there, at least one.
public sealed record TeacherStudio(Guid TenantId, string Name, string Slug, int PerWeek);

public enum StudentVisitOutcome { Came, Missed, Cancelled }

public sealed record StudentVisit(Guid SlotId, DateTimeOffset StartUtc, string Title, string? Place, bool Online, StudentVisitOutcome Outcome);

// DEC-392: «Наступне» on the card of a teacher's student.
public sealed record StudentNextClass(DateTimeOffset StartUtc, string Title, Guid? SlotId = null, string? Place = null, bool Online = false);

// #9279 (board StudentEnrolPlan): a published plan of the teacher offered for a student; AlreadyOn — the student holds an active enrolment in it, so it is shown with its reason and not offered.
public sealed record PlanChoice(Guid PathId, string Title, int StepCount, bool AlreadyOn);
