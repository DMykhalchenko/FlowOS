// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Web.Conversations;
using FlowOS.Web.Localization;
using FlowOS.Modules.Platform.Domain.Privacy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Privacy;

// Each operation resolves its handler from a fresh DI child scope instead of constructor-injecting
// three of them, so an overlapping read from PrivacySettingsBody's own page never shares (and races
// on) the one circuit-scoped DbContext (#2453). See ADR-0014, StudioSettingsClient.
public sealed class PrivacyRequestClient : IPrivacyRequestClient
{
    /// <summary>Board PrivacyCorrection (D52-X84): the field takes up to 1000 characters.</summary>
    public const int MaxCorrectionLength = MyPrivacy.MaxCorrectionLength;

    private readonly IServiceScopeFactory _scopeFactory;

    public PrivacyRequestClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<PrivacyRequestDto>> GetMyRequestsAsync(Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetMyPrivacyRequestsQueryHandler>();
        return await handler.HandleAsync(new GetMyPrivacyRequestsQuery(new PlatformActorId(actorId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PrivacyRequestResult> RequestDataExportAsync(Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<RequestDataExportHandler>();
        try
        {
            await handler.HandleAsync(new RequestDataExportCommand(new PlatformActorId(actorId)), cancellationToken).ConfigureAwait(false);
            return PrivacyRequestResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            return PrivacyRequestResult.Fail(ex.Message);
        }
    }

    public async Task<PrivacyRequestResult> RequestDataCorrectionAsync(Guid actorId, string description, CancellationToken cancellationToken)
    {
        var text = description?.Trim() ?? string.Empty;
        if (text.Length == 0 || text.Length > MaxCorrectionLength)
            return PrivacyRequestResult.Fail("privacy.correction_text_invalid");

        var actor = new PlatformActorId(actorId);
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        // Asked before the message is written: a second open correction is refused, and a refused one must not leave a message behind.
        var mine = await sp.GetRequiredService<GetMyPrivacyRequestsQueryHandler>()
            .HandleAsync(new GetMyPrivacyRequestsQuery(actor), cancellationToken).ConfigureAwait(false);
        if (mine.Any(r => r.RequestType == nameof(PrivacyRequestType.DataCorrection) && r.Status == nameof(PrivacyRequestStatus.Requested)))
            return PrivacyRequestResult.Fail("privacy.request_already_pending");

        // Accepted limit: the message is written first and the request second, so a race (two tabs) or a refusal other than «already pending» can leave a marked message
        // with no request, and a retry writes it again. The pre-check above closes the ordinary case; the reverse order would file a request nobody can answer from.
        var mark = sp.GetRequiredService<IStringLocalizer<SharedResource>>()["PrivacySettings.CorrectionThreadMark"].Value;
        var sent = await sp.GetRequiredService<IConversationsClient>()
            .SendToSupportAsync(actorId, null, $"{mark} · {text}", cancellationToken).ConfigureAwait(false);
        if (sent.Kind != ConversationsResultKind.Success)
            return PrivacyRequestResult.Fail(sent.Message ?? "privacy.correction_not_sent");

        try
        {
            await sp.GetRequiredService<RequestDataCorrectionHandler>()
                .HandleAsync(new RequestDataCorrectionCommand(actor), cancellationToken).ConfigureAwait(false);
            return PrivacyRequestResult.Ok(sent.Value);
        }
        catch (InvalidOperationException ex)
        {
            return PrivacyRequestResult.Fail(ex.Message);
        }
    }

    public async Task<PrivacyRequestStatusDto?> FindRequestByIdAsync(Guid requestId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetPrivacyRequestByIdQueryHandler>();
        return await handler
            .HandleAsync(new GetPrivacyRequestByIdQuery(new PrivacyRequestId(requestId)), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<MyDataExportDto?> GetMyDataExportAsync(Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetMyDataExportQueryHandler>();
        var now = (scope.ServiceProvider.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow();
        return await handler.HandleAsync(new GetMyDataExportQuery(new PlatformActorId(actorId), now), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PrivacyRequestResult> RequestAccountDeletionAsync(Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<RequestAccountDeletionHandler>();
        try
        {
            await handler.HandleAsync(new RequestAccountDeletionCommand(new PlatformActorId(actorId)), cancellationToken).ConfigureAwait(false);
            return PrivacyRequestResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            return PrivacyRequestResult.Fail(ex.Message);
        }
    }

    public async Task<PrivacyRequestResult> CancelRequestAsync(Guid actorId, Guid requestId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<CancelMyPrivacyRequestHandler>();
        try
        {
            await handler.HandleAsync(new CancelMyPrivacyRequestCommand(new PlatformActorId(actorId), new PrivacyRequestId(requestId)), cancellationToken).ConfigureAwait(false);
            return PrivacyRequestResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            return PrivacyRequestResult.Fail(ex.Message);
        }
    }
}
