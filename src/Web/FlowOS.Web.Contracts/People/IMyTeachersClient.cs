// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Memberships;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.People;

// «Мої викладачі» (#7501, DEC-283) — the student's own view of who sees what. Keyed only by the acting person's
// PlatformActorId (PEOPLE-001): a teacher is a platform actor, a space is a tenant the person is a CRM client of.
public interface IMyTeachersClient
{
    Task<MyTeachersDto> GetAsync(PlatformActorId studentId, CancellationToken cancellationToken);

    // Show = null returns the channel to the student's global setting. Refused for a closed channel.
    Task SetDisclosureAsync(PlatformActorId studentId, PlatformActorId teacherId, TeacherContactDisclosureKind channel, bool? show, CancellationToken cancellationToken);

    // The card of one teacher (#12907, board MyTeacherCard): the rows «Відвідування» and «Абонемент». Read when the card opens, not for every row of the list.
    Task<MyTeacherCardDto> GetCardAsync(PlatformActorId studentId, PlatformActorId teacherId, CancellationToken cancellationToken);

    // One-way (INV-REL-007): the edge row and the bookings stay, the contact and the right to write go.
    Task RemoveAsync(PlatformActorId studentId, PlatformActorId teacherId, CancellationToken cancellationToken);
}

// What the student sees of one teacher. The phone/email are the student's OWN account values, present only so the sheet
// can say which number the teacher can call; a channel the account lacks, or that the student does not share (DEC-391),
// has no value here and cannot be switched on from this sheet (an override only narrows).
public sealed record MyTeacherRowDto(
    PlatformActorId ActorId,
    string DisplayName,
    string? AvatarUrl,
    string? DisclosedPhone,
    string? DisclosedEmail,
    bool PhoneVisible,
    bool EmailVisible,
    // #12907 — the row of «Мої»: the teacher's disciplines and the student's next booked class with them (board MyTeachers). Trailing and defaulted, so the callers that build a row without them are unchanged.
    IReadOnlyList<string>? Disciplines = null,
    DateTimeOffset? NextClassUtc = null,
    string? NextClassTitle = null,
    Guid? NextSlotId = null,
    // The class's place line and whether it has an online room: the «Де» of the desk board and the «Онлайн» filter. Null / false when no class is booked.
    string? NextClassPlace = null,
    bool NextClassOnline = false,
    // D52-X108 (#13701) — set for a teacher the student has no link with and was only taught by in a space: the name of that space (empty for a class with no space) and the teacher's public slug. Such a row carries no contact.
    string? ViaSpace = null,
    string? Slug = null);

// «Відвідування» (the classes of this teacher the student attended) and «Абонемент» (the current abonement this teacher sold to the student; never a space's).
public sealed record MyTeacherCardDto(int AttendedCount, DateTimeOffset? LastAttendedAt, MyTeacherAbonementDto? Abonement, string? Slug = null);

public sealed record MyTeacherAbonementDto(string PlanName, int RemainingVisits, bool IsUnlimited, DateTimeOffset ValidUntil);

/// <param name="Place">The district of the space in the reader's language, else its city; null when the space names neither.</param>
/// <param name="LogoRef">The opaque media key of the logo of the space, never an address.</param>
public sealed record MySpaceRowDto(Guid TenantId, string Name, string? Slug = null, string? Place = null, string? LogoRef = null);

public sealed record MyTeachersDto(IReadOnlyList<MyTeacherRowDto> Teachers, IReadOnlyList<MySpaceRowDto> Spaces, SpacesSeeDto? SpacesSee = null);

/// <summary>D52-V1: what a space the person attends is shown, one switch for every space. Null while «Показувати просторам» is off the release, so nothing is claimed.</summary>
public sealed record SpacesSeeDto(bool Phone, bool Email);
