// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Domain.Zoom;

public readonly record struct ZoomConnectionId(Guid Value)
{
    public static ZoomConnectionId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString();
}
