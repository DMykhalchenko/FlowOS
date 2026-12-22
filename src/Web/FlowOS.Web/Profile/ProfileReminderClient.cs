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
