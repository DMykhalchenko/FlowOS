// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.Integrations;

public readonly record struct PractitionerIntegrationId(Guid Value)
{
    public static PractitionerIntegrationId New() => new(Guid.NewGuid());
    public static PractitionerIntegrationId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}
