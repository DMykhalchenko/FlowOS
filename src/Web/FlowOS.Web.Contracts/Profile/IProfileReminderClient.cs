// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Admin;
using FlowOS.Web.Components;
using FlowOS.Web.Notifications;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Settings;
using System.Security.Claims;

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

/// <summary>Reads the profile reminders of «Потребує дії» (D52-P11).</summary>
public interface IProfileReminderClient
{
    /// <summary>The incomplete, not hidden roles, student first. Empty when nothing could be read: a reminder is never a reason the feed fails.</summary>
    Task<IReadOnlyList<ProfileReminder>> GetAsync(ClaimsPrincipal user, PlatformActorId actorId, CancellationToken cancellationToken);

    /// <summary>«Більше не нагадувати»: the reminder of this role is hidden for good, on every device of the person.</summary>
    Task HideAsync(PlatformActorId actorId, ProfileReminder reminder, CancellationToken cancellationToken);
}
