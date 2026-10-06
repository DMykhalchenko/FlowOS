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
}

// Which seat the list is read from: a teacher sees their clients, students and followers; a student sees the
// teachers who hold channel-right on their edge and their own followers. Never mixed (PEOPLE-001).
public enum PeopleLens
{
    Teacher,
    Student,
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
    IReadOnlyList<PersonAction> Actions);

public sealed record PeoplePageDto(IReadOnlyList<PersonRowDto> Rows, int Total, PeopleCountsDto Counts);
