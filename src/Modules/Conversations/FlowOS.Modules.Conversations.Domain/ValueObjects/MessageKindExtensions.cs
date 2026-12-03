// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Conversations.Domain.ValueObjects;

public static class MessageKindExtensions
{
    /// <summary>A welcome is not an exchange: no push, no sound, and an operator does not see it as the platform's answer (D52-X60).</summary>
    public static bool IsWelcome(this MessageKind kind) => kind is MessageKind.WelcomeStudent or MessageKind.WelcomeTeaching;

    public static MessageKind ToMessageKind(this WelcomeKind kind) => kind switch
    {
        WelcomeKind.Student => MessageKind.WelcomeStudent,
        WelcomeKind.Teaching => MessageKind.WelcomeTeaching,
        _ => throw new InvalidOperationException("conversations.welcome_kind_unknown"),
    };
}
