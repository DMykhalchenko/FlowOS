// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Memberships.Application.Commands;

// Internal sweep — no public command, so it carries no actor.
public sealed record ExpireTeacherGiftsCommand(DateTimeOffset Now, int BatchSize = ExpireTeacherGiftsCommand.DefaultBatchSize)
{
    public const int DefaultBatchSize = 200;
}

// #12603 — a teacher's gift nobody activated in time is stored as Expired. There is no Order or Payment behind it (the buyer paid the teacher directly), so the Expired state
// is itself the debt: the teacher's «повернути гроші» reads it. Committed per row, like the space's sweep.
public sealed class ExpireTeacherGiftsHandler
{
    private readonly ITeacherMembershipRepository _repository;
    private readonly ILogger<ExpireTeacherGiftsHandler> _logger;

    public ExpireTeacherGiftsHandler(ITeacherMembershipRepository repository, ILogger<ExpireTeacherGiftsHandler> logger)
    {
        _repository = repository;
        _logger = logger;
    }

    public async Task<int> HandleAsync(ExpireTeacherGiftsCommand command, CancellationToken cancellationToken)
    {
        var due = await _repository.GetIssuedGiftsPastDateAsync(command.Now, command.BatchSize, cancellationToken).ConfigureAwait(false);

        var expired = 0;
        foreach (var gift in due)
        {
            gift.Expire(command.Now);

            if (await _repository.TrySaveConcurrentlyAsync(gift, cancellationToken).ConfigureAwait(false))
                expired++;
            else
                _logger.LogInformation("Teacher gift {GiftId} was changed by another writer while the expiry sweep held it; left as it is.", gift.Id.Value);
        }

        return expired;
    }
}
