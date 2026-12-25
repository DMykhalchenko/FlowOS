// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Platform;

public sealed record OperatorDeveloperRow(
    Guid Id,
    string DisplayName,
    DateTimeOffset RegisteredAt,
    bool IsVerified,
    OperatorDeveloperSuspension? Suspension,
    IReadOnlyList<OperatorDeveloperApp> Apps);
