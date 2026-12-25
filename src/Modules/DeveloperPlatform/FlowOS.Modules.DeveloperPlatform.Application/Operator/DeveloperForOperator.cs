// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;

namespace FlowOS.Modules.DeveloperPlatform.Application.Operator;

/// <summary>One developer as the operator's list shows them. No contact data: the display name is all the account holds of a person.</summary>
public sealed record DeveloperForOperator(
    DeveloperAccountId Id,
    string DisplayName,
    DateTimeOffset RegisteredAt,
    bool IsVerified,
    DeveloperSuspensionKind? SuspensionKind,
    string? SuspensionReason,
    DateTimeOffset? SuspendedAt,
    IReadOnlyList<DeveloperAppForOperator> Apps);

public sealed record DeveloperAppForOperator(AppRegistrationId Id, string Name, AppVisibility Visibility);
