// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Scheduling;

// #6957 / DEC-165 — the default class format and room link, per owner: the teacher for a venue-less class,
// the studio for its own. The link is a secret of the same class as a slot's, so this is a Web-only read
// for the owner's settings and the create form — it is on no DTO, event or public surface.
// D52-B1 / #10300: the studio's «cancel if too few bookings» pre-fill rides along on the read (null = nothing is chosen). It is
// written by SetLowAttendanceRuleForStudioAsync alone, never by SetForStudioAsync, so saving the format cannot clear it.
// #13155 (D52-X104): RemindBelow is the «Нагадати» default — the space's rule is one of nothing, that, or MinBookings (cancel).
// #7677: the hours the space reminds «few booked» before a class ride along on the same read (Tenant.DefaultLowAttendanceWarningHours until chosen).
public sealed record ClassDefaults(ClassFormat? Format, string? MeetingLink, MinBookingsRule? MinBookings = null, int LowAttendanceWarningHours = Tenant.DefaultLowAttendanceWarningHours, int? RemindBelow = null)
{
    public static ClassDefaults None { get; } = new(null, null);
}

public interface IClassDefaultsClient
{
    Task<ClassDefaults> GetForTeacherAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    Task<ClassDefaults> GetForStudioAsync(TenantId tenantId, CancellationToken cancellationToken);

    // #13155: only the hours a studio reminds «few booked» before a class — a teacher whose class sits in the studio's hall reads this, never the studio's other defaults (its room link is a secret).
    Task<int> GetLowAttendanceHoursAsync(TenantId tenantId, CancellationToken cancellationToken);

    // Pro-gated on a change INTO an Online format or a link: refuses with platform.pro_required.
    Task SetForTeacherAsync(PlatformActorId actorId, ClassDefaults defaults, CancellationToken cancellationToken);

    Task SetForStudioAsync(TenantId tenantId, ClassDefaults defaults, CancellationToken cancellationToken);

    // #13155 (D52-X104): the whole rule at once — the cancel pair, the reminder's minimum, or neither (nothing); both is refused.
    Task SetLowAttendanceRuleForStudioAsync(TenantId tenantId, MinBookingsRule? cancel, int? remindBelow, CancellationToken cancellationToken);

    Task SetLowAttendanceHoursForStudioAsync(TenantId tenantId, int hours, CancellationToken cancellationToken);
}
