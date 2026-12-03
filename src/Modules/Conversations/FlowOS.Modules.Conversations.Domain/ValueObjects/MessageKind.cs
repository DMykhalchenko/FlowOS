// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Conversations.Domain.ValueObjects;

/// <summary>
/// What a message is (D52-X60). The table stores it as a string; <c>MessageSent</c> carries it as a number, so every value is written
/// out and a new one is only appended.
/// </summary>
public enum MessageKind
{
    /// <summary>Somebody wrote it.</summary>
    Regular = 0,

    /// <summary>The founder's welcome to a new person, posted when the account is created.</summary>
    WelcomeStudent = 1,

    /// <summary>The founder's second welcome, posted when a teaching role appears (a practitioner profile or a space).</summary>
    WelcomeTeaching = 2,
}
