// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Web.Privacy;

// #13964 — the facts of the web's «Приватність» (PrivacySettingsBody), read for the app. Every operation of the client below opens its own scope (ADR-0014).
internal sealed class MyPrivacyClient(IPrivacyRequestClient privacy) : IMyPrivacyClient
{
    public async Task<MyPrivacy> GetAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        var requests = await privacy.GetMyRequestsAsync(actor.Value, cancellationToken);
        var export = await privacy.GetMyDataExportAsync(actor.Value, cancellationToken);
        return new MyPrivacy(
            LatestOf(requests, PrivacyRequestType.DataExport),
            export?.AvailableUntilUtc,
            LatestOf(requests, PrivacyRequestType.DataCorrection) is { State: MyPrivacyRequestState.Open },
            LatestOf(requests, PrivacyRequestType.AccountDeletion));
    }

    public async Task<MyPrivacy> RequestCopyAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        var result = await privacy.RequestDataExportAsync(actor.Value, cancellationToken);
        if (!result.Success)
            throw Refusal(result, "privacy.copy_not_requested");

        return await GetAsync(actor, cancellationToken);
    }

    public async Task<MyPrivacyCorrection> CorrectAsync(PlatformActorId actor, string text, CancellationToken cancellationToken)
    {
        var result = await privacy.RequestDataCorrectionAsync(actor.Value, text, cancellationToken);
        return result is { Success: true, ConversationId: { } conversation } ? new MyPrivacyCorrection(conversation) : throw Refusal(result, "privacy.correction_not_sent");
    }

    // The client below may answer with a sentence (support's own refusal) instead of a code.
    private static InvalidOperationException Refusal(PrivacyRequestResult result, string otherwise) =>
        new(result.ErrorCode is { } code && DomainErrorLocalizer.IsDomainErrorCode(code) ? code : otherwise);

    // A request the person withdrew is as if it had not been made.
    private static MyPrivacyRequest? LatestOf(IReadOnlyList<PrivacyRequestDto> requests, PrivacyRequestType kind)
    {
        var mine = requests.Where(r => r.RequestType == kind.ToString()).ToList();
        if (mine.FirstOrDefault(r => r.Status == nameof(PrivacyRequestStatus.Requested)) is { } open)
            return new(MyPrivacyRequestState.Open, open.RequestedAtUtc);

        return mine.Where(r => r.Status is nameof(PrivacyRequestStatus.Completed) or nameof(PrivacyRequestStatus.Rejected))
            .Select(r => new MyPrivacyRequest(r.Status == nameof(PrivacyRequestStatus.Completed) ? MyPrivacyRequestState.Completed : MyPrivacyRequestState.Rejected, r.ResolvedAtUtc ?? r.RequestedAtUtc))
            .MaxBy(r => r.At);
    }
}
