// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.Feeds;

public readonly record struct PractitionerFeedTokenId(Guid Value)
{
    public static PractitionerFeedTokenId New() => new(Guid.NewGuid());
    public static PractitionerFeedTokenId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}
