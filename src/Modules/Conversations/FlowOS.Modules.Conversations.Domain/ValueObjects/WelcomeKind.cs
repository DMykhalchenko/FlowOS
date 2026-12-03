// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Conversations.Domain.ValueObjects;

/// <summary>Which of the founder's two welcomes is posted (D52-X60): the one at sign-up, or the one when a teaching role appears.</summary>
public enum WelcomeKind
{
    Student = 0,
    Teaching = 1,
}
