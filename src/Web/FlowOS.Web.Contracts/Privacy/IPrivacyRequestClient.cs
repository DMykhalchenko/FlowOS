// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Web.Conversations;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Privacy;

public interface IPrivacyRequestClient
{
    Task<IReadOnlyList<PrivacyRequestDto>> GetMyRequestsAsync(Guid actorId, CancellationToken cancellationToken);

    Task<PrivacyRequestResult> RequestDataExportAsync(Guid actorId, CancellationToken cancellationToken);

    Task<PrivacyRequestResult> RequestAccountDeletionAsync(Guid actorId, CancellationToken cancellationToken);

    /// <summary>
    /// #10541 (DEC-303 item 1, D52-X84) — the person asks for a correction. What they wrote goes into «Підтримка FlowOS» as the first message,
    /// marked «Запит на виправлення даних», and the request lands in the operator queue as «Виправлення». The text is required (nothing to fix
    /// without it); the result names the conversation so the confirmation can open it.
    /// </summary>
    Task<PrivacyRequestResult> RequestDataCorrectionAsync(Guid actorId, string description, CancellationToken cancellationToken);

    /// <summary>DEC-326: the person withdraws their own deletion request before the spaces are notified.</summary>
    Task<PrivacyRequestResult> CancelRequestAsync(Guid actorId, Guid requestId, CancellationToken cancellationToken);

    // #3855 — by request id, not by actor: the caller on /data-deletion?code=… is anonymous.
    Task<PrivacyRequestStatusDto?> FindRequestByIdAsync(Guid requestId, CancellationToken cancellationToken);

    /// <summary>#12191 — the person's assembled export still inside its link's window, or null: what «Приватність» offers to download.</summary>
    Task<MyDataExportDto?> GetMyDataExportAsync(Guid actorId, CancellationToken cancellationToken);
}

public sealed record PrivacyRequestResult(bool Success, string? ErrorCode = null, Guid? ConversationId = null)
{
    public static PrivacyRequestResult Ok() => new(true);

    public static PrivacyRequestResult Ok(Guid conversationId) => new(true, null, conversationId);
    public static PrivacyRequestResult Fail(string errorCode) => new(false, errorCode);
}
