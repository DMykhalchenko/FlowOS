// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.Commands;

public sealed record BindTelegramIdentityCommand(
    TenantId TenantId,
    long TelegramUserId,
    long? TelegramChatId,
    PlatformActorId? ActorId,
    string? DisplayName,
    string? LanguageCode);

public sealed class BindTelegramIdentityHandler
{
    private readonly ITelegramIdentityBindingRepository _repository;

    public BindTelegramIdentityHandler(ITelegramIdentityBindingRepository repository)
        => _repository = repository;

    // ONE ACTIVE BINDING PER PERSON (#2685).
    //
    // The natural key of a binding is (tenant, telegram_user_id) — one row per TELEGRAM ACCOUNT. Since
    // #2671 a binding names a PERSON, so one person can own two rows, and nothing stopped BOTH being
    // Active. Delivery resolves with `FindActiveByActorIdAsync` → `FirstOrDefaultAsync`, so it would send
    // to WHICHEVER ROW THE SCAN MET FIRST: connect a new Telegram account and you might keep receiving on
    // the old one. Silent — no error, no duplicate, just the wrong chat.
    //
    // The fix is to REVOKE the previous one, not to refuse the new one. Refusing is a cliff, and this
    // aggregate has already learned that lesson once: «a privacy control you cannot undo is not a control,
    // it is a cliff» (#2570, see Reconnect). Someone who loses access to their old Telegram account — the
    // ordinary reason to connect a new one — could then never receive anything again, and could not fix it
    // themselves, because the only disconnect control hangs off the binding they no longer control.
    //
    // «I moved to a new Telegram account» is what a person means by this, and it is what it now does.
    public async Task<TelegramBindingDto> HandleAsync(
        BindTelegramIdentityCommand command,
        CancellationToken cancellationToken)
    {
        var existing = await _repository.FindAsync(command.TenantId, command.TelegramUserId, cancellationToken);

        if (existing is not null)
        {
            if (existing.Status == TelegramBindingStatus.Active)
                throw new InvalidOperationException("telegram.binding.already_active");

            if (command.ActorId.HasValue)
                await RevokePreviousAsync(command.TenantId, command.ActorId.Value, command.TelegramUserId, cancellationToken)
                    .ConfigureAwait(false);

            if (command.ActorId.HasValue && existing.Status == TelegramBindingStatus.Pending)
                existing.Activate(command.ActorId.Value);

            // Connecting again after disconnecting (#2570). Without this the person's own «Disconnect»
            // would be a cliff: the row stays Revoked forever and `Activate` refuses it, so they could
            // never receive anything again. See TelegramIdentityBinding.Reconnect.
            if (command.ActorId.HasValue && existing.Status == TelegramBindingStatus.Revoked)
                existing.Reconnect(command.ActorId.Value);

            await _repository.SaveChangesAsync(cancellationToken);
            return TelegramBindingDto.From(existing);
        }

        var binding = TelegramIdentityBinding.CreatePending(
            command.TenantId,
            command.TelegramUserId,
            command.TelegramChatId,
            command.DisplayName,
            command.LanguageCode);

        if (command.ActorId.HasValue)
        {
            await RevokePreviousAsync(command.TenantId, command.ActorId.Value, command.TelegramUserId, cancellationToken)
                .ConfigureAwait(false);

            binding.Activate(command.ActorId.Value);
        }

        await _repository.AddAsync(binding, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);
        return TelegramBindingDto.From(binding);
    }

    // The person's PREVIOUS Telegram account, if they had one. Revoked — not left Active beside the new
    // one — so «which chat do we deliver to» has exactly one answer. Scoped to a DIFFERENT telegram_user_id:
    // re-binding the same account is a reconnect, not a move, and must not revoke the row it is about to
    // activate.
    private const string ReplacedByNewAccount = "replaced_by_new_telegram_account";

    private async Task RevokePreviousAsync(
        TenantId tenantId, PlatformActorId actorId, long newTelegramUserId, CancellationToken cancellationToken)
    {
        var previous = await _repository
            .FindActiveByActorIdAsync(tenantId, actorId, cancellationToken)
            .ConfigureAwait(false);

        if (previous is null || previous.TelegramUserId == newTelegramUserId)
            return;

        previous.Revoke(ReplacedByNewAccount);
    }
}
