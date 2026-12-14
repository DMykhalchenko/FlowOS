// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.DeveloperPlatform.Domain.Access;

public readonly record struct AppClientSecretId(Guid Value)
{
    public static AppClientSecretId New() => new(Guid.NewGuid());
}
