using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;

namespace FlowOS.Modules.Notifications.Application.Commands;

public sealed record MarkNotificationsReadByRecipientCommand(
    TenantId TenantId, IReadOnlyCollection<string> RecipientRefs, DateTimeOffset ReadAtUtc);

public sealed class MarkNotificationsReadByRecipientHandler
{
    private readonly INotificationRepository _repository;

    public MarkNotificationsReadByRecipientHandler(INotificationRepository repository) => _repository = repository;

    public Task HandleAsync(MarkNotificationsReadByRecipientCommand command, CancellationToken cancellationToken)
        => _repository.MarkReadByRecipientRefsAsync(
            command.TenantId, command.RecipientRefs, command.ReadAtUtc, cancellationToken);
}
