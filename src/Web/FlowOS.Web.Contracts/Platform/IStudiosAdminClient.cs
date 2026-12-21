// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.PlatformAdmin;
using FlowOS.Modules.Booking.Application.PlatformAdmin;
using FlowOS.Modules.CRM.Application.PlatformAdmin;
using FlowOS.Modules.Integrations.Application.PlatformAdmin;
using FlowOS.Modules.Leasing.Application.PlatformAdmin;
using FlowOS.Modules.Payments.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.PlatformAdmin;
using FlowOS.Modules.Telegram.Application.PlatformAdmin;
using FlowOS.Web.Overview;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Platform;

public sealed record StudiosResult<T>(T? Value, string? Error)
{
    public bool Ok => Error is null;

    public static StudiosResult<T> Success(T value) => new(value, null);

    public static StudiosResult<T> Fail(string error) => new(default, error);
}

/// <summary>
/// The platform operator's studio directory (#5978) and its three status actions (#5979). Separate from any
/// studio-facing client: every call here spans tenants, so the only callers are surfaces behind
/// <c>AuthorizationPolicies.PlatformAdmin</c>.
/// </summary>
public interface IStudiosAdminClient
{
    Task<StudiosResult<StudioPage>> ListAsync(
        string? term, int skip, string operatorId, CancellationToken cancellationToken, StudioListFilter filter = StudioListFilter.All);

    /// <returns>Success with a null value when no such studio exists — and no audit entry, nothing was opened.</returns>
    Task<StudiosResult<StudioDetail?>> GetAsync(Guid studioId, string operatorId, CancellationToken cancellationToken);

    /// <summary>
    /// Suspend, reactivate or deactivate one studio. The operator is the signed-in one, and the change and its audit
    /// entry are one transaction. Domain refusals (<c>tenant.reason_required</c>, <c>tenant.already_deactivated</c>,
    /// <c>tenant.not_found</c>) come back as the error, verbatim.
    /// </summary>
    Task<StudiosResult<TenantStatusChangeResult>> ChangeStatusAsync(
        Guid studioId, StudioStatusAction action, string? reason, string operatorId, CancellationToken cancellationToken);

    /// <summary>
    /// The studio's status as it is now, and nothing else. Not audited, because it discloses no personal data — it
    /// is how the page learns what became of a write whose outcome it could not read.
    /// </summary>
    Task<StudiosResult<TenantStatus?>> GetStatusAsync(Guid studioId, CancellationToken cancellationToken);

    /// <summary>
    /// The closed value a suspension shows its owner (DEC-296, #7540) — never the operator's free text. Not audited: a
    /// closed set discloses nothing, and the page asks only for a studio whose opening was audited.
    /// </summary>
    Task<StudiosResult<SuspensionDisplayReason>> GetSuspensionReasonAsync(Guid studioId, CancellationToken cancellationToken);

    /// <summary>
    /// The «Оплата клієнтів» section (Payments). Its own call and its own failure, so one failing section does not
    /// blank the page; the page calls it only after <see cref="GetAsync"/> opened (and audited) the studio.
    /// </summary>
    Task<StudiosResult<IReadOnlyList<StudioPaymentConnection>>> GetPaymentConnectionsAsync(
        Guid studioId, string operatorId, CancellationToken cancellationToken);

    /// <summary>
    /// The «Інтеграції» section (Integrations). Same contract as <see cref="GetPaymentConnectionsAsync"/>: its own
    /// call, its own failure, and called only after the studio's opening was audited.
    /// </summary>
    Task<StudiosResult<IReadOnlyList<StudioIntegration>>> GetIntegrationsAsync(
        Guid studioId, string operatorId, CancellationToken cancellationToken);

    /// <summary>
    /// The «Telegram-бот» section (Telegram). Same contract as <see cref="GetPaymentConnectionsAsync"/>; a success
    /// with a null value means the studio has no bot — a fact, where a failure is not.
    /// </summary>
    Task<StudiosResult<StudioTelegramBot?>> GetTelegramBotAsync(
        Guid studioId, string operatorId, CancellationToken cancellationToken);

    /// <summary>
    /// «Учні N» on the studio card (D34-S2): a number, never a person. Same contract as <see cref="GetPaymentConnectionsAsync"/> — its own
    /// call, its own failure, called only after the studio's opening was audited.
    /// </summary>
    Task<StudiosResult<int>> GetStudentCountAsync(Guid studioId, string operatorId, CancellationToken cancellationToken);

    /// <summary>
    /// «Цього тижня N записів» on the studio card (D34-S2, D33-T2): the not-cancelled bookings of the classes that start in the current
    /// Monday-first week in the studio zone (<see cref="StudioTime"/>, one for the platform). A number, never a person. Same contract as <see cref="GetStudentCountAsync"/>.
    /// </summary>
    Task<StudiosResult<int>> GetWeekBookingsAsync(Guid studioId, string operatorId, CancellationToken cancellationToken);

    /// <summary>
    /// «Активність» of the list (D34-S1): when each of these spaces last had a booking requested or held and closed a class — the later of the two,
    /// a moment and never a person. A space with neither is absent from the result. Booking and Attendance are asked separately (neither reads the other)
    /// and one failing is a failure of the whole read: a half answer would show a space as quieter than it is.
    /// </summary>
    Task<StudiosResult<IReadOnlyDictionary<Guid, DateTimeOffset>>> GetActivityAsync(
        IReadOnlyCollection<Guid> studioIds, string operatorId, CancellationToken cancellationToken);

    /// <summary>
    /// «Ліміти» of the studio card (D34-S2, owner answer 2026-11-26): the plan's limit AND the space's use, side by side — the rentable halls (Leasing) and
    /// the online classes of the studio's current week (Scheduling), each with the limit Platform states for the space (null with Pro). Numbers only. Same contract
    /// as <see cref="GetStudentCountAsync"/> — its own call, its own failure, called only after the studio's opening was audited.
    /// </summary>
    Task<StudiosResult<StudioLimits>> GetLimitsAsync(Guid studioId, string operatorId, CancellationToken cancellationToken);

    /// <summary>
    /// «Власник» of the studio card (D34-S2): the name of the owner the card shows first, null when that person has no profile. Its own call and its own failure, called only after the studio's
    /// opening was audited; the account must be one of the studio's owners.
    /// </summary>
    Task<StudiosResult<string?>> GetOwnerNameAsync(Guid studioId, Guid ownerAccountId, string operatorId, CancellationToken cancellationToken);

    /// <summary>
    /// «Написати власнику» (D34-K7, D52-X40, DEC-425): the operator writes to the studio's owners and administrators in the space's thread «Підтримка FlowOS». The reason is
    /// required and goes to the Audit only; a refusal comes back as its domain code (a reason too short, an empty text). Returns the conversation's id.
    /// </summary>
    Task<StudiosResult<Guid>> WriteToOwnerAsync(Guid studioId, string? text, string? reason, string operatorId, CancellationToken cancellationToken);

    /// <summary>The operator's own first name as the space will read it («Данило · Підтримка FlowOS»), or null when their profile has none. Not audited: it is the operator's own.</summary>
    Task<StudiosResult<string?>> GetOperatorFirstNameAsync(string operatorId, CancellationToken cancellationToken);
}

/// <summary>A null limit is «no limit» (a space with Pro); the use is always a number, because «без ліміту» still shows what the space uses.</summary>
public sealed record StudioLimits(int? HallsLimit, int HallsUsed, int? OnlineLimit, int OnlineUsed)
{
    public bool HasNoLimit => HallsLimit is null && OnlineLimit is null;
}
