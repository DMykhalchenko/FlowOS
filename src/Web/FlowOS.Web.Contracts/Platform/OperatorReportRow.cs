// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Platform;

// An open violation report; StudioName is null when the operator filed it.
public sealed record OperatorReportRow(
    Guid Id, Guid AppId, string AppName, string DeveloperName, bool IsSecurity, string Description, string? StudioName,
    DateTimeOffset FiledAt, string? Response, DateTimeOffset? RespondedAt);
