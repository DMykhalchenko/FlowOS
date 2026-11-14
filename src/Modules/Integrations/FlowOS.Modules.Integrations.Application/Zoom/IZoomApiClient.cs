// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.Zoom;

// The Zoom REST API as this module needs it. Every method throws ZoomApiException on a failure, typed so the
// caller can tell «Zoom said no» from «we do not know what Zoom did».
public interface IZoomApiClient
{
    Task<ZoomTokens> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken);

    Task<ZoomTokens> RefreshAsync(string refreshToken, CancellationToken cancellationToken);

    // GET /users/me — the id and the plan (Licensed or Basic) of the person who authorised.
    Task<ZoomAccount> GetAccountAsync(string accessToken, CancellationToken cancellationToken);

    Task<ZoomMeeting> CreateMeetingAsync(string accessToken, ZoomMeetingSpec spec, CancellationToken cancellationToken);

    // A meeting that is already gone is not an error: the end state the caller wants is reached.
    Task DeleteMeetingAsync(string accessToken, long meetingId, CancellationToken cancellationToken);

    // GET /users/me/meetings?type=upcoming, every page.
    Task<IReadOnlyList<ZoomListedMeeting>> ListUpcomingMeetingsAsync(string accessToken, CancellationToken cancellationToken);
}
