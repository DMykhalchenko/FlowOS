// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Application.Queries;

namespace FlowOS.Modules.Memberships.Application.Commands;

// Internal sweep — no public command, so it carries no actor.
public sealed record LapseTeacherGiftOrdersCommand(DateTimeOffset Now, int BatchSize = LapseTeacherGiftOrdersCommand.DefaultBatchSize)
{
    public const int DefaultBatchSize = 200;
}

// #12603 (D52-X88) — an order the teacher did not confirm in seven days is cancelled. Committed per row: the teacher's press on one order must not roll the others back.
public sealed class LapseTeacherGiftOrdersHandler
{
    private readonly ITeacherMembershipRepository _repository;

    public LapseTeacherGiftOrdersHandler(ITeacherMembershipRepository repository) => _repository = repository;

    public async Task<int> HandleAsync(LapseTeacherGiftOrdersCommand command, CancellationToken cancellationToken)
    {
        var due = await _repository.GetDueGiftOrdersAsync(command.Now, command.BatchSize, cancellationToken).ConfigureAwait(false);

        var lapsed = 0;
        foreach (var order in due)
        {
            if (!order.IsDue(command.Now))
                continue;

            order.Lapse(command.Now);
            if (await _repository.TrySaveConcurrentlyAsync(order, cancellationToken).ConfigureAwait(false))
                lapsed++;
        }

        return lapsed;
    }
}
