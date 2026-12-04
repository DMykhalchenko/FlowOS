// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Media;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using FlowOS.Modules.Relationships.Application.Commands;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Privacy;

// DEC-303 (#7556) — the person's own account goes with an executed deletion request: the passkeys, the OpenIddict tokens and the avatar file (#12132) first, then
// the person's clients in every space and their payer records (ErasePersonClientsHandler), then the account row itself becomes a tombstone (EraseDeletedAccountHandler). The same signal the module-local erasures read
// (PrivacyRequestCompleted, AccountDeletion).
//
// Idempotent, and ordered so a retry finishes the job: the tombstone is written LAST, because a redelivery that found it first would skip
// the passkeys and tokens that were still left.
public sealed class PlatformAccountErasureHandler : IOutboxEventHandler
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PlatformAccountErasureHandler(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public string EventType => typeof(FlowOS.Modules.Platform.Domain.Privacy.PrivacyRequestCompleted).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<PrivacyRequestCompletedPayload>(message.Payload);

        // A MISSING RequestType would default to ordinal 0 (DataExport) and silently skip a real deletion — an unreadable erasure is loud.
        if (payload?.ActorId is null || payload.RequestType is null)
            throw new InvalidOperationException("outbox.privacy_request_completed_unreadable");

        if (payload.RequestType.Value != PrivacyRequestType.AccountDeletion)
            return;

        var actorId = new PlatformActorId(payload.ActorId.Value);
        using var scope = _scopeFactory.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        if (await users.FindByIdAsync(actorId.Value.ToString()).ConfigureAwait(false) is { IsDeleted: false } user)
        {
            foreach (var passkey in await users.GetPasskeysAsync(user).ConfigureAwait(false))
                await users.RemovePasskeyAsync(user, passkey.CredentialId).ConfigureAwait(false);

            await scope.ServiceProvider.GetRequiredService<IOtherSessionsRevoker>()
                .RevokeAsync(user.Id, cancellationToken).ConfigureAwait(false);

            // #12132 (owner, 04.12: «стираємо й файли, не лише посилання») — the face's FILE goes from storage, not only the reference. Deleted while the account still points at it: the tombstone
            // (EraseDeletedAccountHandler, below) clears the reference, so a failure here leaves it in place for the redelivery, and deleting a file that is already gone is not an error.
            if (!string.IsNullOrWhiteSpace(user.AvatarRef))
                await scope.ServiceProvider.GetRequiredService<IMediaStore>().DeleteAsync(MediaRef.From(user.AvatarRef), cancellationToken).ConfigureAwait(false);
        }

        // The history of the spaces first (it needs the links the account still carries), the account tombstone last.
        await scope.ServiceProvider.GetRequiredService<ErasePersonClientsHandler>()
            .HandleAsync(actorId, cancellationToken).ConfigureAwait(false);

        // #7673 (R8, F11) — the profile the person kept as a student (declared disciplines, city) is theirs and goes with the account; it stays a row for the edges that point at it.
        await scope.ServiceProvider.GetRequiredService<EraseStudentProfileHandler>()
            .HandleAsync(new EraseStudentProfileCommand(actorId), cancellationToken).ConfigureAwait(false);

        // #12068 — the Pro card the person saved for their own subscription stops being chargeable: revoked, its token erased.
        await scope.ServiceProvider.GetRequiredService<ErasePersonBillingMethodsHandler>()
            .HandleAsync(new ErasePersonBillingMethodsCommand(actorId), cancellationToken).ConfigureAwait(false);

        await scope.ServiceProvider.GetRequiredService<EraseDeletedAccountHandler>()
            .HandleAsync(new EraseDeletedAccountCommand(actorId), cancellationToken).ConfigureAwait(false);
    }

    private sealed record GuidValue(Guid Value);

    private sealed record PrivacyRequestCompletedPayload(GuidValue? ActorId, PrivacyRequestType? RequestType);
}
