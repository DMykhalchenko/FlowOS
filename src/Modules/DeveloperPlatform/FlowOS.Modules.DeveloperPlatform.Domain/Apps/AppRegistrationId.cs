// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.DeveloperPlatform.Domain.Apps;

public readonly record struct AppRegistrationId(Guid Value)
{
    public static AppRegistrationId New() => new(Guid.NewGuid());
}
