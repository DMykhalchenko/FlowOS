// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;

public readonly record struct AppMisconductReportId(Guid Value)
{
    public static AppMisconductReportId New() => new(Guid.NewGuid());
}
