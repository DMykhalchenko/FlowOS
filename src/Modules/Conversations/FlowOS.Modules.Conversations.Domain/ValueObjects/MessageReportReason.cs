// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Conversations.Domain.ValueObjects;

/// <summary>What is wrong with a message or a person, in the words of the board ChatReport (#14135). Stored by name.</summary>
public enum MessageReportReason
{
    Insult = 0,
    Threat = 1,
    Spam = 2,
    Fraud = 3,
    Obscene = 4,
    Other = 5,
}
