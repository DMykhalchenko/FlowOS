// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Telegram.Application.Ports;

namespace FlowOS.Modules.Telegram.Application.Commands;

// #5975, DEC-136/DEC-137 action B — "Відкликати Telegram-привʼязку". Independent of the merge action (A):
// this removes one door, never an account, and needs none of the merge's orchestration.
public sealed record RevokePlatformTelegramBindingByOperatorCommand(
    PlatformActorId Operator, Guid AccountId, string Reason);

public static class TelegramRepairRules
{
    // Each module keeps its own copy of this constant rather than referencing another module's
    // (AGENTS.md → Architecture Rules) — see AccountControlRules.MinReasonLength in Platform for the
    // sibling copy this one deliberately duplicates rather than depends on.
    public const int MinReasonLength = 10;
}

public sealed class RevokePlatformTelegramBindingByOperatorHandler
{
    private readonly IPlatformTelegramBindingRepository _repository;
    private readonly IPlatformTelegramBindingAdminReader _adminReader;

    public RevokePlatformTelegramBindingByOperatorHandler(
        IPlatformTelegramBindingRepository repository, IPlatformTelegramBindingAdminReader adminReader)
    {
        _repository = repository;
        _adminReader = adminReader;
    }

    public async Task HandleAsync(
        RevokePlatformTelegramBindingByOperatorCommand command, CancellationToken cancellationToken)
    {
        var reason = command.Reason.Trim();
        if (reason.Length < TelegramRepairRules.MinReasonLength)
            throw new InvalidOperationException("identity_repair.reason_required");

        var actorId = PlatformActorId.From(command.AccountId);
        var bindings = await _repository.ListActiveByActorAsync(actorId, cancellationToken).ConfigureAwait(false);
        if (bindings.Count == 0)
            throw new InvalidOperationException("identity_repair.binding_not_active");

        // Activation supersedes an actor's own older bindings (PlatformTelegramVerificationHandler), so at
        // most one is ever active for a given actor; more than one is an invariant this method finds, not a
        // shape the caller can be asked to disambiguate.
        if (bindings.Count > 1)
            throw new InvalidOperationException("telegram.platform_binding.more_than_one_active");

        var binding = bindings[0];

        // Re-proved here, server-side, in the request that acts (spec → Repair actions): the operator saw a
        // hint on the page, never the authority. Never offered for the sole active binding of its Telegram
        // user — that is a working sign-in, not the FlowOS#5876 defect shape this page reports.
        var duplicated = await _adminReader.ListUsersActiveUnderMultipleActorsAsync(cancellationToken)
            .ConfigureAwait(false);
        if (!duplicated.Any(d => d.TelegramUserId == binding.TelegramUserId))
            throw new InvalidOperationException("identity_repair.binding_is_only_active");

        binding.RevokeByOperator(command.Operator, reason, DateTimeOffset.UtcNow);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
