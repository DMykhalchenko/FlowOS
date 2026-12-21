// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Notifications;

public interface INotificationsAdminClient
{
    Task<NotificationsAdminResult<IReadOnlyList<NotificationDto>>> GetPendingAsync(
        Guid tenantId,
        CancellationToken cancellationToken);

    Task<NotificationsAdminResult<NotificationDto>> RequestAsync(
        Guid tenantId,
        NotificationRequestInput input,
        CancellationToken cancellationToken);

    Task<NotificationsAdminResult<IReadOnlyList<NotificationPreferenceDto>>> GetPreferencesAsync(
        Guid tenantId,
        string recipientId,
        CancellationToken cancellationToken);

    // #2678 — the preferences that belong to the PERSON, not to a studio. No tenantId, because the
    // notification these configure (`collaboration.invited`) is written under the tenant of a studio the
    // person has not met: there is no tenant to pass, and pretending otherwise is the bug.
    Task<NotificationsAdminResult<IReadOnlyList<NotificationPreferenceDto>>> GetPlatformPreferencesAsync(
        Guid actorId,
        CancellationToken cancellationToken);

    Task<NotificationsAdminResult<NotificationPreferenceDto>> SetPlatformPreferenceAsync(
        Guid actorId,
        string notificationType,
        NotificationChannel channel,
        bool isEnabled,
        CancellationToken cancellationToken);

    // #2861 — the person's quiet-hours window. Per-actor and tenant-agnostic, like the platform preferences.
    Task<NotificationsAdminResult<QuietHoursDto>> GetQuietHoursAsync(
        Guid actorId,
        string fallbackTimeZoneId,
        CancellationToken cancellationToken);

    Task<NotificationsAdminResult<QuietHoursDto>> SetQuietHoursAsync(
        Guid actorId,
        bool isEnabled,
        TimeOnly start,
        TimeOnly end,
        string timeZoneId,
        CancellationToken cancellationToken);

    // DEC-267 — «Пропускати в тихі години»: the kinds the person lets through their window.
    Task<NotificationsAdminResult<QuietHoursDto>> SetQuietHoursExceptionsAsync(
        Guid actorId,
        QuietHoursPassThrough passThrough,
        string timeZoneId,
        CancellationToken cancellationToken);

    // #2862 — the person's digest cadence (off / daily). Per-actor, tenant-agnostic.
    Task<NotificationsAdminResult<DigestPreferenceDto>> GetDigestCadenceAsync(
        Guid actorId,
        CancellationToken cancellationToken);

    // D52-X27 (#11364) — whom the person is to events beyond the CRM and the roles: a student of a class booked without a studio, a leader who is an instructor linked to the account. Read here so the
    // groups of push types show to everyone who is told something, not only to a client of a space or a holder of the Teacher role.
    Task<PushRelations> GetPushRelationsAsync(Guid actorId, CancellationToken cancellationToken);

    Task<NotificationsAdminResult<DigestPreferenceDto>> SetDigestCadenceAsync(
        Guid actorId,
        DigestCadence cadence,
        CancellationToken cancellationToken);

    Task<NotificationsAdminResult<NotificationPreferenceDto>> SetPreferenceAsync(
        Guid tenantId,
        string recipientId,
        string notificationType,
        NotificationChannel channel,
        bool isEnabled,
        CancellationToken cancellationToken);

    // #2863 — the studio's tenant-level notification defaults (StudioOwner/Admin). Tenant-scoped: the
    // defaults a recipient inherits when they have expressed no preference of their own.
    Task<NotificationsAdminResult<TenantNotificationDefaultsDto>> GetTenantDefaultsAsync(
        Guid tenantId,
        CancellationToken cancellationToken);

    Task<NotificationsAdminResult<TenantNotificationDefaultsDto>> SetTenantDefaultsAsync(
        Guid tenantId,
        bool operationalEnabled,
        bool emailEnabledByDefault,
        bool telegramEnabledByDefault,
        CancellationToken cancellationToken);

    Task<NotificationsAdminResult<TenantNotificationDefaultsDto>> SetTenantDefaultQuietHoursAsync(
        Guid tenantId,
        bool enabled,
        TimeOnly start,
        TimeOnly end,
        string timeZoneId,
        CancellationToken cancellationToken);

    Task<NotificationsAdminResult<int>> GetUnreadCountAsync(
        Guid tenantId,
        CancellationToken cancellationToken);

    Task<NotificationsAdminResult<bool>> MarkAllReadAsync(
        Guid tenantId,
        CancellationToken cancellationToken);

    // #7149 — the studios' logo media keys (Tenant.LogoRef, an opaque key, never a URL) for the studio rows of
    // the notification settings. A studio with no logo is simply absent from the result.
    Task<IReadOnlyDictionary<Guid, string>> GetStudioLogoRefsAsync(
        IReadOnlyCollection<Guid> tenantIds,
        CancellationToken cancellationToken);
}

public sealed record NotificationRequestInput(
    NotificationChannel Channel,
    string TemplateKey,
    string RecipientRef,
    string CorrelationKey);

public sealed record NotificationsAdminResult<T>(
    NotificationsAdminResultKind Kind,
    T? Value = default,
    string? Message = null)
{
    public static NotificationsAdminResult<T> Success(T value) =>
        new(NotificationsAdminResultKind.Success, value);

    public static NotificationsAdminResult<T> ValidationError(string message) =>
        new(NotificationsAdminResultKind.ValidationError, Message: message);

    public static NotificationsAdminResult<T> Failure(string message) =>
        new(NotificationsAdminResultKind.Failure, Message: message);
}

public enum NotificationsAdminResultKind
{
    Success,
    ValidationError,
    Failure
}

// D52-X27 — see GetPushRelationsAsync.
public sealed record PushRelations(bool HasBookings, bool LeadsAClass, bool HasPaid, bool HasSeek = false, bool HasHallSeek = false);
