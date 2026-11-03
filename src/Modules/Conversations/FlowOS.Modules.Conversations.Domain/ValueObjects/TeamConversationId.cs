// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Conversations.Domain.ValueObjects;

public readonly record struct TeamConversationId(Guid Value)
{
    public static TeamConversationId New() => new(Guid.NewGuid());
    public static TeamConversationId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}
