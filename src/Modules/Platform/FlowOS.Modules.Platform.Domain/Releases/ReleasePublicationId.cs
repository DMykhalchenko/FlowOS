// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Releases;

public readonly record struct ReleasePublicationId(Guid Value)
{
    public static ReleasePublicationId New() => new(Guid.NewGuid());
}
