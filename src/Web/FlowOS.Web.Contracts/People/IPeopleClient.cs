// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Compliance.Application.Commands;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Security;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.People;

// «Люди» (#6950) — the teacher, student and space lenses. The first two are keyed only by the acting person's
// PlatformActorId, the Space lens only by the active TenantId (PEOPLE-001): no response mixes the two sides.
public interface IPeopleClient
{
    Task<PeoplePageDto> GetTeacherPeopleAsync(PlatformActorId teacherId, PeopleQuery query, CancellationToken cancellationToken);

    // D52-X82 (board MyStudentsBooked, #12666): who holds a confirmed seat in a class of the teacher's own that is still to be marked, by the soonest class. The caller removes the people it already lists
    // as students.
    Task<IReadOnlyList<BookedPersonDto>> GetTeacherBookedAsync(PlatformActorId teacherId, DateTimeOffset now, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<BookedPersonDto>>([]);


    // PEOPLE-004: every action delegates to the handler of the aggregate that owns the row. Before it does, the
    // action is checked against what the server currently allows for that person; anything else is refused with
    // people.action_not_available.
    Task ExecuteTeacherActionAsync(PlatformActorId teacherId, PlatformActorId personId, PersonAction action, CancellationToken cancellationToken);

    // The space lens: the studio's CRM clients (paged) and how many people follow it. Followers are a count only —
    // whether the studio may see WHO follows it is #7024 — so that filter returns no rows.
    Task<PeoplePageDto> GetSpacePeopleAsync(TenantId tenantId, PeopleQuery query, CancellationToken cancellationToken);

    Task ExecuteSpaceActionAsync(TenantId tenantId, Guid clientId, PersonAction action, CancellationToken cancellationToken);

    // DEC-153 / DEC-271: the phone a student has disclosed to THIS teacher, for «Подзвонити» on the card; null when the channel is closed, nothing is disclosed, or the account has no phone.
    // A read that returns a phone writes the platform disclosure record in the same call; a refusal writes nothing.
    // DEC-392: the soonest class the teacher owns and the student is booked on; null when there is none.
    Task<StudentNextClass?> GetTeacherStudentNextClassAsync(PlatformActorId teacherId, PlatformActorId studentId, DateTimeOffset now, CancellationToken cancellationToken);

    // Board DeskMyStudents, «Оплати вам»: the last payment this person made to this teacher, read over the last year; null when there is none. Payments a teacher is owed exist only
    // where an order was made (a hall the teacher hotels at, DEC-107), so for a venue-less class there is none and the line is absent, not zero.
    Task<StudentLastPayment?> GetTeacherStudentLastPaymentAsync(PlatformActorId teacherId, PlatformActorId studentId, DateTimeOffset now, CancellationToken cancellationToken) =>
        Task.FromResult<StudentLastPayment?>(null);

    /// <summary>#13594 — the studios, not the teacher's own, where they lead classes (the «У студіях» block of «Мої учні»).</summary>
    Task<IReadOnlyList<TeacherStudio>> GetTeacherStudiosAsync(PlatformActorId teacherId, IReadOnlyCollection<TenantId> ownSpaces, DateTimeOffset now, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<TeacherStudio>>([]);

    // Board MyStudentVisits (#13592): the classes this student had with this teacher, newest first — attended, missed (marked) and cancelled by the student. A class with no mark yet is not listed.
    Task<IReadOnlyList<StudentVisit>> GetTeacherStudentVisitsAsync(PlatformActorId teacherId, PlatformActorId studentId, DateTimeOffset now, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<StudentVisit>>([]);

    // DEC-393: the teacher's private note about a person in their list; read and written by the teacher alone. A write for someone who is not in the teacher's list is refused.
    Task<string?> GetTeacherStudentNoteAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken);

    Task SetTeacherStudentNoteAsync(PlatformActorId teacherId, PlatformActorId studentId, string? note, CancellationToken cancellationToken);

    // The teacher's published plans, each marked when the student is already on it.
    Task<IReadOnlyList<PlanChoice>> GetTeacherPlanChoicesAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken);

    // Enrols the student into one of the teacher's own plans: a student on the teacher's «Мої учні» directly (DEC-435), anyone else through the open-edge gate of the enrolment client (DEC-146 item 4).
    Task EnrolTeacherStudentIntoPlanAsync(PlatformActorId teacherId, PlatformActorId studentId, Guid learningPathId, CancellationToken cancellationToken);

    Task<string?> GetTeacherStudentPhoneAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken);
}
