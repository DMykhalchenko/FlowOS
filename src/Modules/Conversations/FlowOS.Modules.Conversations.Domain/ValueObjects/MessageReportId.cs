// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Conversations.Domain.ValueObjects;

public readonly record struct MessageReportId(Guid Value)
{
    public static MessageReportId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString();
}
