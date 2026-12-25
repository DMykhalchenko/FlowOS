// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;

namespace FlowOS.Modules.DeveloperPlatform.Application.Operator;

/// <summary>A submitted version waiting for the operator, with what the card shows about its app and developer.</summary>
public sealed record VersionForOperator(
    AppRegistrationId AppId,
    string AppName,
    AppVisibility Visibility,
    int Number,
    DateTimeOffset SubmittedAt,
    IReadOnlyList<AppScope> Scopes,
    IReadOnlyList<AppScope> NewScopes,
    string? WebhookUrl,
    string? RedirectUri,
    string DeveloperName,
    DateTimeOffset? DeveloperVerifiedAt,
    DateTimeOffset? DeveloperSuspendedAt,
    DeveloperSuspensionKind? DeveloperSuspensionKind);
