namespace FlowOS.Modules.Practitioner.Domain.HostFacet;

public readonly record struct HostFacetActivationId(Guid Value)
{
    public static HostFacetActivationId New() => new(Guid.NewGuid());
}
