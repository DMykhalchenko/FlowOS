// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

public readonly record struct DocumentSigningRequestId(Guid Value)
{
    public static DocumentSigningRequestId New() => new(Guid.NewGuid());
}
