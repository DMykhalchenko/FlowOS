// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;

namespace FlowOS.Modules.Telegram.Application.PlatformAdmin;

public sealed record GetStudioTelegramBotForOperatorQuery(OperatorContext Operator, Guid StudioId);

/// <summary>
/// Whether a studio has a Telegram bot, for the operator's studio detail (#6029).
/// </summary>
/// <remarks>
/// Writes no audit entry of its own, deliberately: it is composed into the studio detail, whose opening the
/// Platform module has already recorded once (<c>platform.studios.open</c>, spec → Audit: «once per opening,
/// not once per section»), and Telegram cannot reference Platform's trail. The mandatory
/// <see cref="OperatorContext"/> is what keeps the read attributable and the caller an operator surface.
/// There is no recorded bot failure anywhere in this module (the webhook health check probes Telegram live,
/// process-wide, and stores nothing per studio), so none is reported: a health state this query cannot know
/// is not invented for it.
/// </remarks>
public sealed class GetStudioTelegramBotForOperatorHandler
{
    private readonly IPlatformAdminTelegramBotRepository _bots;

    public GetStudioTelegramBotForOperatorHandler(IPlatformAdminTelegramBotRepository bots) => _bots = bots;

    public Task<StudioTelegramBot?> HandleAsync(GetStudioTelegramBotForOperatorQuery query, CancellationToken cancellationToken)
        => _bots.FindForStudioAsync(query.StudioId, cancellationToken);
}
