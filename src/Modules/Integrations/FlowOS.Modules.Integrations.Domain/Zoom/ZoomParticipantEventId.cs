// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Domain.Zoom;

public readonly record struct ZoomParticipantEventId(Guid Value)
{
    public static ZoomParticipantEventId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString();
}
