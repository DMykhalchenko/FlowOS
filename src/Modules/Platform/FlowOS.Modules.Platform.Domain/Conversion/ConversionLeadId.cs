namespace FlowOS.Modules.Platform.Domain.Conversion;

public readonly record struct ConversionLeadId(Guid Value)
{
    public static ConversionLeadId New() => new(Guid.NewGuid());
}
