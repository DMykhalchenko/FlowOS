// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Leasing;

/// <summary>What one hour of a hall's strip is drawn as (D16-R2): free <c>tint</c>, rented <c>take</c>, the space's own schedule <c>ink3</c>. An hour the hall is not
/// offered for — outside its rental hours, or already begun — is <see cref="Empty"/>: no fill, so it is never mistaken for a free hour (owner, Q6, 2026-10-18).</summary>
public enum HallCell
{
    Empty = 0,
    Free = 1,
    Rented = 2,
    OwnSchedule = 3,
}

/// <summary>One day of one hall: <see cref="SpaceHallsClient.StripFromHour"/>–<see cref="SpaceHallsClient.StripToHour"/> as cells, and the free hours WITHIN that strip — the figure under the day
/// counts what the strip shows, so a hall let from 06:00 to 23:00 says 15, not 17 (the number and the picture are one window).</summary>
public sealed record HallStripDay(DateOnly Date, IReadOnlyList<HallCell> Cells, int FreeHours);

/// <summary>A hall of the space. <see cref="Rentable"/> is false for a hall with no rental terms or one switched off («Не здається», Q7): its strip then shows only the own
/// schedule, and it carries no price.</summary>
public sealed record SpaceHall(
    Guid HallId, string Name, int Capacity, bool Rentable, long HourPriceKopecks, long EveningPriceKopecks, IReadOnlyList<HallStripDay> Days);

/// <summary>The week from today on the studio's calendar. <see cref="FreeHoursOf"/> is the figure under a day: the sum of free hours over ALL halls (Q3).</summary>
public sealed record SpaceHallsOverview(IReadOnlyList<DateOnly> Dates, IReadOnlyList<SpaceHall> Halls)
{
    public int FreeHoursOf(DateOnly date) => Halls.Sum(h => h.Days.FirstOrDefault(d => d.Date == date)?.FreeHours ?? 0);
}

/// <summary>A request waiting for the studio's «Підтвердити» (D16-R3). <see cref="StartLocal"/> is the start of the window on the studio's own clock;
/// <see cref="RequesterName"/> is short («Марія Б.») or null when the person has no profile name to show.</summary>
public sealed record HallRequestRow(Guid RequestId, Guid HallId, string HallName, string? RequesterName, DateTimeOffset StartLocal, DateTimeOffset EndLocal);

/// <summary>One request as its sheet shows it (board RentRequest, #11641): who asks by their whole name, the hall, the window on the studio's clock and the rent the confirmation would record —
/// null when the hall no longer has rental terms, which the confirmation itself refuses.
/// About the teacher (#13164) only what the world already sees: <see cref="HeldClasses"/> is the person's tally of held classes across FlowOS, the line of their public page, and <see cref="ProfileSlug"/>
/// is null when that page does not answer.</summary>
public sealed record HallRequestDetail(
    Guid RequestId, string HallName, string? RequesterName, DateTimeOffset StartLocal, DateTimeOffset EndLocal, long? PriceKopecks,
    int HeldClasses = 0, string? ProfileSlug = null);

/// <summary>#7360 — the Web seam of «Зали» inside the space's «Розклад». The tenant is the signed-in host's, passed by the caller from the session and never read from a field.</summary>
public interface ISpaceHallsClient
{
    Task<bool> HasHallsAsync(TenantId tenant, CancellationToken cancellationToken);

    Task<SpaceHallsOverview> GetAsync(TenantId tenant, CancellationToken cancellationToken);

    /// <summary>The requests that still wait for the studio and can still be confirmed, soonest window first. Under automatic confirmation there are none: a request is
    /// confirmed in the same unit of work as the asking (D16-R3).</summary>
    Task<IReadOnlyList<HallRequestRow>> PendingRequestsAsync(TenantId tenant, CancellationToken cancellationToken);

    /// <summary>The one request a row of «Потребує дії» names; null once it can no longer be confirmed (answered, cancelled, its window begun) or is not this studio's.</summary>
    Task<HallRequestDetail?> PendingRequestAsync(TenantId tenant, Guid requestId, CancellationToken cancellationToken);

    /// <summary>Confirms through the hall-rental command; a refusal (<c>hall_rental.window_taken</c>, <c>not_pending</c>, …) travels as its code.</summary>
    Task ConfirmAsync(TenantId tenant, Guid requestId, CancellationToken cancellationToken);

    /// <summary>The studio refuses a pending request (D18-H2 «Відхилити»): the hours are free again and the teacher is told. A refusal (<c>hall_rental.already_terminal</c>, <c>not_found</c>, …) travels as its code.</summary>
    Task DeclineAsync(TenantId tenant, Guid requestId, CancellationToken cancellationToken);
}
