// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.DeveloperPlatform;

// The first read resources of the public API (ADR-0028): the studio's classes and who is booked on one, by internal
// identifier only. A name or a contact of a student needs a Client scope and has no resource here.
internal static class PublicApiReads
{
    public static readonly TimeSpan MaxWindow = TimeSpan.FromDays(93);

    public static async Task<IResult> ClassesAsync(
        TenantId tenantId, string? from, string? to,
        IScheduleSlotRepository slots, IHallRepository halls, IStudioInstructorRepository instructors, CancellationToken cancellationToken)
    {
        if (!TryInstant(from, out var start) || !TryInstant(to, out var end) || end <= start || end - start > MaxWindow)
            return Results.Json(new Dictionary<string, string> { ["error"] = "invalid_request" }, statusCode: StatusCodes.Status400BadRequest);

        var found = (await slots.GetInWindowAsync(tenantId, start, end, cancellationToken).ConfigureAwait(false))
            .Where(IsTheStudios)
            .ToList();
        var hallNames = (await halls.GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false))
            .ToDictionary(h => h.Id, h => h.Name);
        var instructorNames = (await instructors.GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false))
            .ToDictionary(i => i.Id, i => i.DisplayName);

        return Results.Json(new Dictionary<string, object>
        {
            ["classes"] = found.Select(slot => new Dictionary<string, object?>
            {
                ["id"] = slot.Id.Value,
                ["title"] = slot.Title,
                ["discipline"] = slot.Discipline,
                ["starts_at"] = slot.TimeRange?.StartUtc,
                ["ends_at"] = slot.TimeRange?.EndUtc,
                ["status"] = Name(slot.Status),
                ["capacity"] = slot.Capacity,
                ["hall"] = slot.HallId is { } hall && hallNames.TryGetValue(hall, out var hallName) ? Named(hall.Value, hallName) : null,
                ["instructor"] = slot.InstructorId is { } instructor && instructorNames.TryGetValue(instructor, out var who)
                    ? Named(instructor.Value, who)
                    : null,
            }).ToArray(),
        });
    }

    public static async Task<IResult> BookingsAsync(
        TenantId tenantId, Guid classId, IScheduleSlotRepository slots, IBookingRepository bookings, CancellationToken cancellationToken)
    {
        var slot = await slots.FindAsync(new ScheduleSlotId(classId), tenantId, cancellationToken).ConfigureAwait(false);
        if (slot is null || !IsTheStudios(slot))
            return Results.Json(new Dictionary<string, string> { ["error"] = "not_found" }, statusCode: StatusCodes.Status404NotFound);

        var found = await bookings.GetBySlotAsync(tenantId, new SlotId(classId), cancellationToken).ConfigureAwait(false);
        return Results.Json(new Dictionary<string, object>
        {
            ["bookings"] = found.Select(booking => new Dictionary<string, object?>
            {
                ["id"] = booking.Id.Value,
                ["status"] = Name(booking.Status),
                ["attendance_mode"] = Name(booking.AttendanceMode),
                ["requested_at"] = booking.RequestedAtUtc,
                ["confirmed_at"] = booking.ConfirmedAtUtc,
                ["cancelled_at"] = booking.CancelledAtUtc,
                // A person who booked without being the studio's client is known by a platform id, which is the same across studios.
                ["client_id"] = booking.SubjectKind == BookingSubjectKind.Client ? booking.SubjectId : null,
            }).ToArray(),
        });
    }

    // A class a teacher holds in a rented hall carries the hall's tenant but is the teacher's (owner ruling 2026-12-14,
    // as for webhooks); a draft is nobody's to read yet.
    private static bool IsTheStudios(ScheduleSlot slot) =>
        slot.Owner.Kind != SlotOwnerKind.Practitioner && slot.Status != ScheduleSlotStatus.Draft && !slot.CreationPending;

    private static Dictionary<string, object> Named(Guid id, string name) => new() { ["id"] = id, ["name"] = name };

    private static string Name<T>(T value) where T : struct, Enum => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString());

    private static bool TryInstant(string? text, out DateTimeOffset instant)
    {
        return DateTimeOffset.TryParse(
            text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out instant);
    }
}
