// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;

namespace FlowOS.Modules.Messenger.Application.Commands;

public sealed record BindMessengerIdentityCommand(
    TenantId TenantId,
    MetaPageId PageId,
    MessengerSurface Surface,
    string PageScopedUserId,
    PlatformActorId? ActorId,
    string? DisplayName,
    string? LocaleCode);

// The inbound-webhook entry point for correlating a PSID/IGSID (#3858, mirrors BindTelegramIdentityHandler
// exactly, including the ONE ACTIVE BINDING PER PERSON rule from #2685 — the same
// FindActiveByActorIdAsync → FirstOrDefaultAsync delivery-resolution shape applies here, so the same
// "two Active rows for one actor" hazard applies too).
public sealed class BindMessengerIdentityHandler
{
    private const string ReplacedByNewAccount = "replaced_by_new_messenger_account";

    private readonly IMessengerIdentityBindingRepository _repository;

    public BindMessengerIdentityHandler(IMessengerIdentityBindingRepository repository)
        => _repository = repository;

    public async Task<MessengerIdentityBinding> HandleAsync(
        BindMessengerIdentityCommand command, CancellationToken cancellationToken)
    {
        var existing = await _repository.FindAsync(
            command.TenantId, command.PageId, command.Surface, command.PageScopedUserId, cancellationToken);

        if (existing is not null)
        {
            if (existing.Status == MessengerBindingStatus.Active)
                throw new InvalidOperationException("messenger.binding.already_active");

            if (command.ActorId.HasValue)
                await RevokePreviousAsync(
                    command.TenantId, command.ActorId.Value, command.PageId, command.Surface,
                    command.PageScopedUserId, cancellationToken).ConfigureAwait(false);

            if (command.ActorId.HasValue && existing.Status == MessengerBindingStatus.Pending)
                existing.Activate(command.ActorId.Value);

            // Connecting again after disconnecting — see MessengerIdentityBinding.Reconnect.
            if (command.ActorId.HasValue && existing.Status == MessengerBindingStatus.Revoked)
                existing.Reconnect(command.ActorId.Value);

            await _repository.SaveChangesAsync(cancellationToken);
            return existing;
        }

        var binding = MessengerIdentityBinding.CreatePending(
            command.TenantId, command.PageId, command.PageScopedUserId, command.Surface,
            command.DisplayName, command.LocaleCode);

        if (command.ActorId.HasValue)
        {
            await RevokePreviousAsync(
                command.TenantId, command.ActorId.Value, command.PageId, command.Surface,
                command.PageScopedUserId, cancellationToken).ConfigureAwait(false);

            binding.Activate(command.ActorId.Value);
        }

        await _repository.AddAsync(binding, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);
        return binding;
    }

    // The person's PREVIOUS Messenger/Instagram binding on this same Page+Surface, if they had one.
    // Revoked — not left Active beside the new one — so delivery has exactly one answer. Scoped to a
    // DIFFERENT page-scoped id: re-binding the same PSID/IGSID is a reconnect, not a move, and must not
    // revoke the row it is about to activate.
    private async Task RevokePreviousAsync(
        TenantId tenantId, PlatformActorId actorId, MetaPageId pageId, MessengerSurface surface,
        string newPageScopedUserId, CancellationToken cancellationToken)
    {
        var previous = await _repository
            .FindActiveByActorIdAsync(tenantId, actorId, pageId, surface, cancellationToken)
            .ConfigureAwait(false);

        if (previous is null || previous.PageScopedUserId == newPageScopedUserId)
            return;

        previous.Revoke(ReplacedByNewAccount);
    }
}
