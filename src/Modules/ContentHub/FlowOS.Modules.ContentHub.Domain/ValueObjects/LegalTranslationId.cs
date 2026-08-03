namespace FlowOS.Modules.ContentHub.Domain.ValueObjects;

public readonly record struct LegalTranslationId(Guid Value)
{
    public static LegalTranslationId New() => new(Guid.NewGuid());
}
