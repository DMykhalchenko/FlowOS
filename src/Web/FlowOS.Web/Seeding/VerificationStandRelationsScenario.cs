// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.AspNetCore.Identity;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Web.Seeding;

// #10657 — the relations of a viewer to a class that the conformance pass (#10655) could not reach: a person who only follows (EventFollower), the space
// owner booked on a class a teacher leads (EventOwnerBooked), an individual class with a booked and a not-booked student, and a studio-less class with a
// booked and a not-booked student. Same marker as the rest of the stand (the e-mail domain), so a reset of the state stand-verification archives it; every piece is
// create-once and found again by title or by the booking, so a re-run changes nothing. It builds on the classes of VerificationStandStatesScenario and
// VerificationStandExtrasScenario and does nothing while either is missing.
internal sealed class VerificationStandRelationsScenario : ISeedScenario
{
    public const string FollowerEmail = "vstand.follower@" + VerificationStandScenario.EmailDomain;
    public const string SoloStudentEmail = "vstand.solostudent@" + VerificationStandScenario.EmailDomain;
    public const string IndividualTitle = "Хатха · індивідуальне · перевірка";

    private const string HallClassTitle = "Хатха · зал і ведуча · перевірка";
    private const string Discipline = "Hatha";

    public string Name => "verification-stand-relations";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenant = await services.GetRequiredService<ITenantRepository>()
            .FindBySlugAsync(VerificationStandScenario.Slug, cancellationToken).ConfigureAwait(false);
        var users = services.GetRequiredService<UserManager<FlowOSUser>>();
        var host = await users.FindByEmailAsync(VerificationStandScenario.HostEmail).ConfigureAwait(false);
        var teacher = await users.FindByEmailAsync(VerificationStandScenario.ActiveTeacherEmail).ConfigureAwait(false);
        if (tenant is null || host is null || teacher is null)
            return;

        var tenantId = new TenantId(tenant.Id.Value);
        var now = SeedClock.Now(services);

        await EnsureFollowerAsync(services, tenantId, new PlatformActorId(teacher.Id), cancellationToken).ConfigureAwait(false);
        await EnsureOwnerBookedAsync(services, tenantId, new PlatformActorId(host.Id), now, cancellationToken).ConfigureAwait(false);
        await EnsureIndividualClassAsync(services, tenantId, now, cancellationToken).ConfigureAwait(false);
        await EnsureSoloClassStudentAsync(services, users, now, cancellationToken).ConfigureAwait(false);
    }

    // A person who follows the teacher and the space and has no booking anywhere: the follow edges are the whole relation.
    private static async Task EnsureFollowerAsync(IServiceProvider services, TenantId tenantId, PlatformActorId teacher, CancellationToken cancellationToken)
    {
        var follower = await EnsureStudentAsync(services, FollowerEmail, "Ольга Підписана", cancellationToken).ConfigureAwait(false);
        await services.GetRequiredService<FollowActorHandler>()
            .HandleAsync(new FollowActorCommand(follower, teacher), cancellationToken).ConfigureAwait(false);
        await services.GetRequiredService<FollowStudioHandler>()
            .HandleAsync(new FollowStudioCommand(follower, tenantId), cancellationToken).ConfigureAwait(false);
    }

    // The space owner as a student of a class a teacher leads: the host takes a seat on the hall class that the stand's teacher teaches.
    private static async Task EnsureOwnerBookedAsync(
        IServiceProvider services, TenantId tenantId, PlatformActorId host, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var slot = await FindTenantSlotAsync(services, tenantId, HallClassTitle, now, cancellationToken).ConfigureAwait(false);
        if (slot is null)
            return;

        var client = await EnsureLinkedClientAsync(services, tenantId, host, VerificationStandScenario.HostEmail, cancellationToken).ConfigureAwait(false);
        await BookAsync(services, tenantId, slot, client, cancellationToken).ConfigureAwait(false);
    }

    // An individual class: one seat, taken by a student; another student of the space has not booked it. It is led by the stand's named teacher, who has an
    // account: the board EventStudentIndividualTaken offers «Запропонувати свій час» to that teacher, and the sheet draws it only for a class with a linked leader.
    private static async Task EnsureIndividualClassAsync(IServiceProvider services, TenantId tenantId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var instructor = await VerificationStandStatesScenario.EnsureInstructorAsync(services, tenantId, cancellationToken).ConfigureAwait(false);
        await VerificationStandStatesScenario.EnsureInstructorAccountAsync(services, tenantId, instructor, cancellationToken).ConfigureAwait(false);

        var slot = await FindTenantSlotAsync(services, tenantId, IndividualTitle, now, cancellationToken).ConfigureAwait(false);
        if (slot is not null)
            await EnsureIndividualShapeAsync(services, tenantId, slot.Id, instructor, cancellationToken).ConfigureAwait(false);
        else
        {
            var studio = services.GetRequiredService<StudioTime>();
            var startUtc = studio.StartOfDay(studio.Today.AddDays(8)).AddHours(9);
            var created = await services.GetRequiredService<CreateScheduleSlotHandler>()
                .HandleAsync(new CreateScheduleSlotCommand(tenantId, IndividualTitle, startUtc, startUtc.AddHours(1), 1, Discipline, InstructorId: instructor, EventType: ScheduleEventType.Individual), cancellationToken)
                .ConfigureAwait(false);
            slot = new SlotView(created.Id, created.StartUtc, 1);
        }

        var student = await EnsureStudentAsync(services, VerificationStandStatesScenario.StudentEmail, VerificationStandStatesScenario.StudentName, cancellationToken)
            .ConfigureAwait(false);
        var client = await EnsureLinkedClientAsync(services, tenantId, student, VerificationStandStatesScenario.StudentEmail, cancellationToken).ConfigureAwait(false);
        await BookAsync(services, tenantId, slot, client, cancellationToken).ConfigureAwait(false);
    }

    // vstand.solo's priced studio-less class (verification-stand-extras): one student booked on it, the crowd and the follower are not.
    private static async Task EnsureSoloClassStudentAsync(
        IServiceProvider services, UserManager<FlowOSUser> users, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var solo = await users.FindByEmailAsync(VerificationStandExtrasScenario.SoloTeacherEmail).ConfigureAwait(false);
        if (solo is null)
            return;

        var upcoming = await services.GetRequiredService<IScheduleSlotRepository>()
            .GetOwnedOrLedInWindowAsync(new PlatformActorId(solo.Id), [], now, now.AddDays(30), cancellationToken).ConfigureAwait(false);
        if (upcoming.FirstOrDefault() is not { TimeRange: { } range } slot)
            return;

        var student = await EnsureStudentAsync(services, SoloStudentEmail, "Ірина Гостя", cancellationToken).ConfigureAwait(false);
        var bookings = services.GetRequiredService<IBookingRepository>();
        var onSlot = await bookings.GetBySlotIdsAsync([new BookingSlotId(slot.Id.Value)], cancellationToken).ConfigureAwait(false);
        if (onSlot.Any(b => b.Status != BookingStatus.Cancelled && b.SubjectId == student.Value))
            return;

        await services.GetRequiredService<CreateVenuelessBookingHandler>()
            .HandleAsync(
                new CreateVenuelessBookingCommand(student, new BookingSlotId(slot.Id.Value), slot.Capacity ?? 1, BookerIsSlotInstructor: false, range.StartUtc, SlotStatusIsBookingOpen: true) { Author = BookingAuthor.Person },
                cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record SlotView(Guid Id, DateTimeOffset StartUtc, int Capacity);

    // The individual views (boards EventStudentIndividual, EventStudentIndividualTaken) are chosen by the slot's EventType, not by one seat; a stand seeded
    // before #10657's fix holds the class as an ordinary one-seat Class, so it is retyped in place rather than seeded a second time.
    // A class seeded before #12655 is a one-seat Class, and one seeded before this change has no leader: both are put right in place, once.
    private static async Task EnsureIndividualShapeAsync(
        IServiceProvider services, TenantId tenantId, Guid slotId, StudioInstructorId instructor, CancellationToken cancellationToken)
    {
        var slots = services.GetRequiredService<IScheduleSlotRepository>();
        var tracked = await slots.FindAsync(new ScheduleSlotId(slotId), tenantId, cancellationToken).ConfigureAwait(false);
        if (tracked is null || (tracked.EventType == ScheduleEventType.Individual && tracked.InstructorId is not null))
            return;

        if (tracked.EventType != ScheduleEventType.Individual)
            tracked.SetEventType(ScheduleEventType.Individual);
        if (tracked.InstructorId is null)
            tracked.AssignInstructor(instructor);
        await slots.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<SlotView?> FindTenantSlotAsync(
        IServiceProvider services, TenantId tenantId, string title, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var upcoming = await services.GetRequiredService<IScheduleSlotRepository>()
            .GetInWindowAsync(tenantId, now, now.AddDays(30), cancellationToken).ConfigureAwait(false);
        return upcoming.FirstOrDefault(s => s.Title == title) is { TimeRange: { } range } found
            ? new SlotView(found.Id.Value, range.StartUtc, found.Capacity ?? 1)
            : null;
    }

    private static async Task<PlatformActorId> EnsureStudentAsync(IServiceProvider services, string email, string name, CancellationToken cancellationToken)
    {
        var known = await services.GetRequiredService<UserManager<FlowOSUser>>().FindByEmailAsync(email).ConfigureAwait(false);
        return known is null
            ? await DemoPeople.CreateStudentAsync(services, email, name, avatarFile: null, cancellationToken).ConfigureAwait(false)
            : new PlatformActorId(known.Id);
    }

    private static async Task<BookingClientId> EnsureLinkedClientAsync(
        IServiceProvider services, TenantId tenantId, PlatformActorId actor, string email, CancellationToken cancellationToken)
        => new((await services.GetRequiredService<ResolveOrCreateLinkedClientHandler>()
            .HandleAsync(new ResolveOrCreateLinkedClientCommand(tenantId, actor, email), cancellationToken).ConfigureAwait(false)).Value);

    private static async Task BookAsync(IServiceProvider services, TenantId tenantId, SlotView slot, BookingClientId client, CancellationToken cancellationToken)
    {
        var onSlot = await services.GetRequiredService<IBookingRepository>()
            .GetBySlotIdsAsync([new BookingSlotId(slot.Id)], cancellationToken).ConfigureAwait(false);
        if (onSlot.Any(b => b.ClientId == client && b.Status != BookingStatus.Cancelled))
            return;

        await services.GetRequiredService<CreateBookingHandler>()
            .HandleAsync(
                new CreateBookingCommand(
                    tenantId, client, new BookingSlotId(slot.Id), slot.Capacity, TenantSuspended: false,
                    BookerIsSlotInstructor: false, SlotStartUtc: slot.StartUtc, SlotStatusIsBookingOpen: true)
                { Author = BookingAuthor.Person },
                cancellationToken)
            .ConfigureAwait(false);
    }
}
