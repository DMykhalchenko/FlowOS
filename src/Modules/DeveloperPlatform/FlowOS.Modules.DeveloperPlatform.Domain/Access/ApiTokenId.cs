// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.DeveloperPlatform.Domain.Access;

public readonly record struct ApiTokenId(Guid Value)
{
    public static ApiTokenId New() => new(Guid.NewGuid());
}
