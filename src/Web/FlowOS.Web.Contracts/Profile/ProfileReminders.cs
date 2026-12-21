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

/// <summary>The query words shared by the reminder row, the role cards of «Меню» and the settings pages that open a checklist.</summary>
public static class ProfileReminders
{
    public const string OpenProfile = "profile";
    public const string OpenVisibility = "visibility";

    /// <summary><c>from=actual</c>: the checklist was opened from the reminder row, so it offers «Більше не нагадувати».</summary>
    public const string FromActual = "actual";
}
