// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Admin;
using FlowOS.Web.Components;
using FlowOS.Web.Notifications;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Settings;

namespace FlowOS.Web.Profile;

/// <summary>Whose profile a reminder in «Потребує дії» is about (D52-P11): one row per role the person holds.</summary>
public enum ProfileReminderRole
{
    Student = 0,
    Teacher = 1,
    Space = 2,
}

/// <summary>
/// «Профіль · N з M · Заповнити» (D52-P11, board <c>ActualProfileTodo</c>): a role whose profile is not complete and whose reminder the person has not hidden.
/// <paramref name="Subject"/> is the actor (student, teacher) or the tenant (space) the hide is kept against; <paramref name="SpaceName"/> names the space's row.
/// </summary>
public sealed record ProfileReminder(ProfileReminderRole Role, int Done, int Total, Guid Subject, string? SpaceName = null)
{
    /// <summary>The value «Більше не нагадувати» is kept under: one per role, for good (<c>PlatformHiddenBanner.IsForGood</c>).</summary>
    public HiddenBannerKind HiddenKind => Role switch
    {
        ProfileReminderRole.Student => HiddenBannerKind.ProfileReminderStudent,
        ProfileReminderRole.Teacher => HiddenBannerKind.ProfileReminderTeacher,
        ProfileReminderRole.Space => HiddenBannerKind.ProfileReminderSpace,
        _ => throw new ArgumentOutOfRangeException(nameof(Role), Role, null),
    };

    /// <summary>
    /// Where «Заповнити» opens the role's checklist: the same sheets the counter on the role card opens, with <c>from=actual</c>, which is what offers
    /// «Більше не нагадувати» there (a sheet opened from the card is how the hidden reminder stays reachable, so it does not offer it).
    /// </summary>
    public string Href => Role switch
    {
        ProfileReminderRole.Student => SettingsPlaces.Href(SettingsPlace.Learn) + "&open=" + ProfileReminders.OpenProfile + "&from=" + ProfileReminders.FromActual,
        ProfileReminderRole.Teacher => SettingsPlaces.Href(SettingsPlace.Teach) + "&open=" + ProfileReminders.OpenVisibility + "&from=" + ProfileReminders.FromActual,
        ProfileReminderRole.Space => SettingsPlaces.Href(SettingsPlace.Space) + "&active=" + SettingsTree.SpaceProfile + "&open=" + ProfileReminders.OpenVisibility
                                     + "&from=" + ProfileReminders.FromActual,
        _ => throw new ArgumentOutOfRangeException(nameof(Role), Role, null),
    };
}

/// <summary>The query words shared by the reminder row, the role cards of «Меню» and the settings pages that open a checklist.</summary>
public static class ProfileReminders
{
    public const string OpenProfile = "profile";
    public const string OpenVisibility = "visibility";

    /// <summary><c>from=actual</c>: the checklist was opened from the reminder row, so it offers «Більше не нагадувати».</summary>
    public const string FromActual = "actual";
}

/// <summary>Reads the profile reminders of «Потребує дії» (D52-P11).</summary>
public interface IProfileReminderClient
{
    /// <summary>The incomplete, not hidden roles, student first. Empty when nothing could be read: a reminder is never a reason the feed fails.</summary>
    Task<IReadOnlyList<ProfileReminder>> GetAsync(ClaimsPrincipal user, PlatformActorId actorId, CancellationToken cancellationToken);

    /// <summary>«Більше не нагадувати»: the reminder of this role is hidden for good, on every device of the person.</summary>
    Task HideAsync(PlatformActorId actorId, ProfileReminder reminder, CancellationToken cancellationToken);
}

// Every client below reads in its own scope (ADR-0014), one after another; the roles are asked on the same tests the role cards of «Меню» use, so a row never offers a
// checklist its settings page cannot open (#12009).
public sealed class ProfileReminderClient(
    ActiveFacetRoles facetRoles,
    IStudentProfileChecklistClient students,
    ITeacherVisibilityClient teachers,
    IStudioSettingsClient studioSettings,
    IHiddenBannerClient hiddenBanners,
    ILogger<ProfileReminderClient> logger) : IProfileReminderClient
{
    public async Task<IReadOnlyList<ProfileReminder>> GetAsync(ClaimsPrincipal user, PlatformActorId actorId, CancellationToken cancellationToken)
    {
        try
        {
            var hidden = (await hiddenBanners.GetAsync(actorId, cancellationToken).ConfigureAwait(false))
                .Where(h => h.Kind is HiddenBannerKind.ProfileReminderStudent or HiddenBannerKind.ProfileReminderTeacher or HiddenBannerKind.ProfileReminderSpace)
                .Select(h => (h.Kind, h.SlotId))
                .ToHashSet();
            var reminders = new List<ProfileReminder>();

            if (await students.GetAsync(user, actorId, cancellationToken).ConfigureAwait(false) is { IsComplete: false } student)
                reminders.Add(new(ProfileReminderRole.Student, student.DoneCount, student.Total, actorId.Value));

            if (await facetRoles.HoldsAsync(user, AppFacet.Teacher).ConfigureAwait(false)
                && (await teachers.GetAsync(actorId, cancellationToken).ConfigureAwait(false))?.Checklist is { } teacher
                && teacher.DoneCount < teacher.Total)
                reminders.Add(new(ProfileReminderRole.Teacher, teacher.DoneCount, teacher.Total, actorId.Value));

            if (TenantOf(user) is { } tenant
                && await facetRoles.HoldsAsync(user, AppFacet.Host).ConfigureAwait(false)
                && await studioSettings.GetVisibilityChecklistAsync(tenant, cancellationToken).ConfigureAwait(false) is { } space
                && space.DoneCount < space.Total
                && !hidden.Contains((HiddenBannerKind.ProfileReminderSpace, tenant.Value)))
            {
                var name = (await studioSettings.GetAsync(tenant, cancellationToken).ConfigureAwait(false))?.Name;
                reminders.Add(new(ProfileReminderRole.Space, space.DoneCount, space.Total, tenant.Value, name));
            }

            return reminders.Where(r => !hidden.Contains((r.HiddenKind, r.Subject))).ToList();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Profile reminders could not be read for actor {ActorId}", actorId.Value);
            return [];
        }
    }

    public Task HideAsync(PlatformActorId actorId, ProfileReminder reminder, CancellationToken cancellationToken) =>
        hiddenBanners.HideAsync(actorId, reminder.HiddenKind, reminder.Subject, alarmSinceUtc: null, cancellationToken);

    private static TenantId? TenantOf(ClaimsPrincipal user) =>
        (user.FindFirst(FlowClaimTypes.TenantIdSnakeCase)?.Value ?? user.FindFirst(FlowClaimTypes.TenantIdCamelCase)?.Value) is { } raw && Guid.TryParse(raw, out var id) ? new TenantId(id) : null;
}
