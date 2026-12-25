// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Platform;

/// <summary>A submitted app version waiting for review. <see cref="Scopes"/> and <see cref="NewScopes"/> are scope names, as persisted.</summary>
public sealed record OperatorVersionRow(
    Guid AppId,
    string AppName,
    bool IsPublic,
    int Number,
    DateTimeOffset SubmittedAt,
    IReadOnlyList<string> Scopes,
    IReadOnlyList<string> NewScopes,
    string? WebhookUrl,
    string? RedirectUri,
    string DeveloperName,
    DateTimeOffset? DeveloperVerifiedAt,
    OperatorDeveloperSuspension? DeveloperSuspension);
