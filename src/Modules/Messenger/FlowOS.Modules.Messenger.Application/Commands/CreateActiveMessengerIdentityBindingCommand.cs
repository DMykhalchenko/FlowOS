using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;

namespace FlowOS.Modules.Messenger.Application.Commands;

public sealed record CreateActiveMessengerIdentityBindingCommand(
    TenantId TenantId,
    MetaPageId PageId,
    string PageScopedUserId,
    MessengerSurface Surface,
    PlatformActorId ActorId,
    string? DisplayName,
    string? LocaleCode);

// Creates a new Active binding, or reconnects a previously revoked one for the same
// (actor, page, surface) triple rather than accumulating duplicate rows for the same person.
public sealed class CreateActiveMessengerIdentityBindingHandler
{
    private readonly IMessengerIdentityBindingRepository _repository;

    public CreateActiveMessengerIdentityBindingHandler(IMessengerIdentityBindingRepository repository)
        => _repository = repository;

    public async Task HandleAsync(CreateActiveMessengerIdentityBindingCommand command, CancellationToken cancellationToken)
    {
        var existing = await _repository.FindActiveByActorIdAsync(
            command.TenantId, command.ActorId, command.PageId, command.Surface, cancellationToken);

        if (existing is not null)
            throw new InvalidOperationException("messenger.binding.already_active");

        var revoked = await _repository.FindAsync(
            command.TenantId, command.PageId, command.Surface, command.PageScopedUserId, cancellationToken);

        if (revoked is not null)
        {
            revoked.Reconnect(command.PageScopedUserId, command.DisplayName, command.LocaleCode);
        }
        else
        {
            var binding = MessengerIdentityBinding.CreateActive(
                command.TenantId, command.PageId, command.PageScopedUserId, command.Surface,
                command.ActorId, command.DisplayName, command.LocaleCode);
            await _repository.AddAsync(binding, cancellationToken);
        }

        await _repository.SaveChangesAsync(cancellationToken);
    }
}
