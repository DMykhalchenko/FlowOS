// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Conversations.Domain.ValueObjects;

public readonly record struct UserMessageTemplateId(Guid Value)
{
    public static UserMessageTemplateId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString();
}
