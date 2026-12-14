// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.DeveloperPlatform.Domain.Accounts;

public readonly record struct DeveloperAccountId(Guid Value)
{
    public static DeveloperAccountId New() => new(Guid.NewGuid());
}
