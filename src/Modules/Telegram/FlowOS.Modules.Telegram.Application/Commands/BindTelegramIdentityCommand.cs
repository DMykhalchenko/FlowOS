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

    public async Task<TelegramBindingDto> HandleAsync(
        BindTelegramIdentityCommand command,
        CancellationToken cancellationToken)
    {
        var existing = await _repository.FindAsync(command.TenantId, command.TelegramUserId, cancellationToken);

        if (existing is not null)
        {
            if (existing.Status == TelegramBindingStatus.Active)
                throw new InvalidOperationException("telegram.binding.already_active");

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
            binding.Activate(command.ActorId.Value);

        await _repository.AddAsync(binding, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);
        return TelegramBindingDto.From(binding);
    }
}
