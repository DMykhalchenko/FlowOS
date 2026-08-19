// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Telegram.Application;

public interface ITelegramUpdateHandler
{
    /// <summary>
    /// The slash command this handler answers, or <c>null</c> for handlers driven by callback
    /// buttons rather than typed commands.
    /// </summary>
    /// <remarks>
    /// This exists so the command list Telegram advertises is DERIVED from the handlers that
    /// exist, rather than maintained beside them (#3053). Before it, the bot advertised nothing at
    /// all while five handlers were registered — and the opposite failure, advertising a command
    /// nobody handles, is the same defect wearing the other face: the user is told about something
    /// that answers with silence. Neither can happen while the list is built from the handlers.
    /// </remarks>
    TelegramCommandDescriptor? Command => null;

    bool CanHandle(TelegramUpdate update);

    Task HandleAsync(TenantId tenantId, TelegramUpdate update, CancellationToken cancellationToken);
}

/// <summary>
/// A command as Telegram will show it in the bot's menu. <paramref name="Command"/> is the bare
/// name without the leading slash — what the Bot API expects — and <paramref name="Description"/>
/// is what the person reads next to it.
/// </summary>
public sealed record TelegramCommandDescriptor(string Command, string Description);
