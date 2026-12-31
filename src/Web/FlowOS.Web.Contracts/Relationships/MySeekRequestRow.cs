// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Web.Relationships;

// One row of «Мої запити» and its sheet (MySeekRequests, MySeekRequestSheet): what the request asks for, with every name already read —
// the discipline in the reader's language, the place, the teacher's short name — so the page never shows a key or an id.
public sealed record MySeekRequestRow(
    Guid Id,
    string? Discipline,
    SessionFormat Format,
    SeekDays Days,
    PartsOfDay Parts,
    TimeOnly? Time,
    string? Place,
    SeekLevel? Level,
    string? TeacherName,
    MySeekRequestState State,
    DateTimeOffset ExpiresAtUtc,
    DateTimeOffset? EndedAtUtc,
    bool TeacherConfirmed = false,
    // The space the request was addressed to (no teacher, a space hint): that space sees the student by name (D52-X63za).
    string? ToSpace = null)
{
    public bool IsLive => State is MySeekRequestState.Live or MySeekRequestState.Ending;
}
