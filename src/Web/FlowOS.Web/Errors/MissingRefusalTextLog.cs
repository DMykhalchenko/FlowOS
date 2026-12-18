// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;

namespace FlowOS.Web.Errors;

/// <summary>#13171 — a person now sees a general sentence for a code with no text, so the code is written here.</summary>
public static partial class MissingRefusalTextLog
{
    public static void Attach(ILogger logger) => DomainErrorLocalizer.MissingText = code => LogNoText(logger, code);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A refusal has no user-facing text: {ErrorCode}")]
    private static partial void LogNoText(ILogger logger, string errorCode);
}
