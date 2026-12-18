// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;

namespace FlowOS.Web.Errors;

/// What a person reads when an action was refused (#13168): the sentence for the code, or the surface's
/// general one. A code with no sentence goes to the log and never to the screen.
public static partial class RefusalText
{
    public static string For(string code, string fallback, ILogger logger)
    {
        if (DomainErrorLocalizer.TryLocalize(code, out var message)) return message;

        LogNoText(logger, code);
        return fallback;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A refusal has no user-facing text: {ErrorCode}")]
    private static partial void LogNoText(ILogger logger, string errorCode);
}
