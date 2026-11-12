// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;

namespace FlowOS.Modules.Platform.Application.Identity;

// DEC-401 / #10222. The password travels in the command and nowhere else: ToString is overridden because a
// positional record prints every property, and a command that reaches a log must not print a secret.
public sealed record CreateReviewAccountCommand(OperatorContext Operator, string Email, string Reason, string Password)
{
    public override string ToString() => $"CreateReviewAccountCommand {{ Email = {Email} }}";
}

public sealed record RevokeReviewAccountCommand(OperatorContext Operator, string Email, string Reason);

public sealed record ReviewAccountCreated(Guid AccountId, DateTimeOffset ExpiresAt);
