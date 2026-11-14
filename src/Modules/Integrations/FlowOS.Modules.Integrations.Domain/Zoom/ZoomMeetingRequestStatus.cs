// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Domain.Zoom;

// Persisted as a string.
public enum ZoomMeetingRequestStatus
{
    // Written BEFORE the call to Zoom; a row stuck here means the process died around the call.
    Requested,
    Created,
    // The call left but its outcome is not known (timeout, dropped connection, 5xx): Zoom may or may not hold the meeting.
    Unknown,
    // Zoom answered and refused; nothing exists on its side.
    Failed,
    // The meeting was removed (the class could not be created, or was cancelled).
    Deleted,
}
