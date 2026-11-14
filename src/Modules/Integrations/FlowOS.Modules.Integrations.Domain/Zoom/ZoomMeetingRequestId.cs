// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Domain.Zoom;

public readonly record struct ZoomMeetingRequestId(Guid Value)
{
    public static ZoomMeetingRequestId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString();
}
