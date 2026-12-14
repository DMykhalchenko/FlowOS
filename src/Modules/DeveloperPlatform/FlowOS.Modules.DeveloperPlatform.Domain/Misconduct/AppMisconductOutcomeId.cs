// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;

public readonly record struct AppMisconductOutcomeId(Guid Value)
{
    public static AppMisconductOutcomeId New() => new(Guid.NewGuid());
}
