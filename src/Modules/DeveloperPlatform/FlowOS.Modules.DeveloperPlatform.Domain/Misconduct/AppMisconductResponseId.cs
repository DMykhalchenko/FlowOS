// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;

public readonly record struct AppMisconductResponseId(Guid Value)
{
    public static AppMisconductResponseId New() => new(Guid.NewGuid());
}
