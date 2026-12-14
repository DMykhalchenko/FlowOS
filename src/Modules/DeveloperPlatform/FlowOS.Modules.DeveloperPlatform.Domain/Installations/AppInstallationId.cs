// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.DeveloperPlatform.Domain.Installations;

public readonly record struct AppInstallationId(Guid Value)
{
    public static AppInstallationId New() => new(Guid.NewGuid());
}
