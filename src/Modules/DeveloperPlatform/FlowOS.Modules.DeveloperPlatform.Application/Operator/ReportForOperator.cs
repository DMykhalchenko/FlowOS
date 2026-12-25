// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;

namespace FlowOS.Modules.DeveloperPlatform.Application.Operator;

public sealed record ReportForOperator(
    AppMisconductReportId Id, AppRegistrationId AppId, string AppName, string DeveloperName, AppMisconductCategory Category,
    string Description, Guid? FiledByStudioId, DateTimeOffset FiledAt, string? Response, DateTimeOffset? RespondedAt);
