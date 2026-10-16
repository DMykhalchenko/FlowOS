// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Conversations.Application.Queries;

/// <summary>Two first sends of one pair raced and this one lost: the pair already has a conversation (A0 note, 4.1).</summary>
public sealed class ConversationPairAlreadyExistsException : Exception
{
    private const string Key = "conversations.pair_already_exists";

    public ConversationPairAlreadyExistsException() : base(Key)
    {
    }

    public ConversationPairAlreadyExistsException(string message) : base(message)
    {
    }

    public ConversationPairAlreadyExistsException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
