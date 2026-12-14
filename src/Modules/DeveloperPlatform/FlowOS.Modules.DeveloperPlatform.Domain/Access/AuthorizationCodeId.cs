// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.DeveloperPlatform.Domain.Access;

public readonly record struct AuthorizationCodeId(Guid Value)
{
    public static AuthorizationCodeId New() => new(Guid.NewGuid());
}
