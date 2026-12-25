// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;

namespace FlowOS.Modules.DeveloperPlatform.Domain.Events;

// A complaint the operator files; a studio's complaint is not an operator act and raises nothing.
public sealed record AppMisconductComplaintFiled(
    AppMisconductReportId ReportId, AppRegistrationId AppId, PlatformActorId OperatorId, string Reason, DateTimeOffset OccurredAt);
