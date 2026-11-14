// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.Zoom;

public sealed record ZoomTokens(string AccessToken, string RefreshToken, int ExpiresInSeconds);

// PlanType is Zoom's own `type`: 1 Basic, 2 Licensed.
public sealed record ZoomAccount(string UserId, int PlanType);

public sealed record ZoomMeetingSpec(string Topic, DateTimeOffset StartsAt, int DurationMinutes, string Agenda);

public sealed record ZoomMeeting(long MeetingId, string JoinUrl);

// What the list returns per meeting: the agenda is cut to 250 characters there, which is why the token comes first.
public sealed record ZoomListedMeeting(long MeetingId, string JoinUrl, string Agenda);
