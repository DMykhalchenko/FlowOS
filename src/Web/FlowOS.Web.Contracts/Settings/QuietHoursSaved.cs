// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Queries;

namespace FlowOS.Web.Settings;

/// <summary>The quiet hours as they stand after a change was asked for, and why it was refused when it was.</summary>
public sealed record QuietHoursSaved(QuietHoursDto QuietHours, string? Refusal = null);
