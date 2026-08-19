// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Privacy;

public readonly record struct PrivacyRequestId(Guid Value)
{
    public static PrivacyRequestId New() => new(Guid.NewGuid());
}
