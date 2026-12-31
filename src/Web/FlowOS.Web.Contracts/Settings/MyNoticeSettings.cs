// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Queries;

namespace FlowOS.Web.Settings;

/// <summary>«Сповіщення»: where notices go besides FlowOS, and the quiet hours by the clock of the asked zone.</summary>
public sealed record MyNoticeSettings(IReadOnlyList<NoticeChannel> Channels, QuietHoursDto QuietHours);
