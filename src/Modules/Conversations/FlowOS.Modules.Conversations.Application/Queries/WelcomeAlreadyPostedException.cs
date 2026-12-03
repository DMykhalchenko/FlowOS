// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Conversations.Application.Queries;

/// <summary>Two deliveries of one welcome raced and this one lost: the thread already holds a welcome of that kind (D52-X60).</summary>
public sealed class WelcomeAlreadyPostedException : Exception
{
    private const string Key = "conversations.welcome_already_posted";

    public WelcomeAlreadyPostedException() : base(Key)
    {
    }

    public WelcomeAlreadyPostedException(string message) : base(message)
    {
    }

    public WelcomeAlreadyPostedException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
