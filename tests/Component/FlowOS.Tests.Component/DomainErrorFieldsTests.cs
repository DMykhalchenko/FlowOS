using System.Reflection;
using FlowOS.BuildingBlocks.Application.Errors;
using Xunit;

namespace FlowOS.Tests.Component;

// D45-V8 (#7650) — «every key has a field or is marked general». A code nobody decided about would reach a form as
// an unclassified string and fall to the general message by accident; the test makes the decision unavoidable.
public sealed class DomainErrorFieldsTests
{
    private static IEnumerable<(string Name, string Code)> AllCodes() =>
        typeof(DomainErrorCodes).GetNestedTypes(BindingFlags.Public)
            .SelectMany(t => t.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)
                .Where(f => f.IsLiteral && f.FieldType == typeof(string))
                .Select(f => ($"{t.Name}.{f.Name}", (string)f.GetRawConstantValue()!)));

    [Fact]
    public void EveryDomainErrorCode_HasADecision_AFieldOrGeneral()
    {
        var codes = AllCodes().ToList();
        Assert.True(codes.Count > 250, $"expected the ~280 codes, found {codes.Count} — the reflection reached nothing");

        var undecided = codes.Where(c => !DomainErrorFields.IsClassified(c.Code)).Select(c => c.Name).ToList();

        Assert.True(undecided.Count == 0,
            "Add each of these to DomainErrorFields (a logical field of Names, or Names.General for a state refusal, a missing "
            + "record, a forbidden actor or a provider fault):\n" + string.Join('\n', undecided));
    }

    [Theory]
    [InlineData("membership.plan_price_invalid", "price")]
    [InlineData("membership.plan_name_invalid", "name")]
    [InlineData("crm.client_email_invalid", "email")]
    [InlineData("practitioner.slug_looks_like_phone", "slug")]
    [InlineData("practitioner.slug_reserved", "slug")]
    [InlineData("practitioner.display_name_looks_like_email", "name")]
    [InlineData("place.amenity_floor_invalid", "amenities")]
    public void AKeyOfAField_NamesThatField(string code, string field)
        => Assert.Equal(field, DomainErrorFields.FieldOf(code));

    [Theory]
    [InlineData("membership.not_found")]
    [InlineData("booking.class_is_full")]
    [InlineData("schedule.import.price_unparseable")]
    [InlineData("tenant.slug_not_found")]
    [InlineData("tenant.gallery_item_not_found")]
    public void AGeneralKey_NamesNoField(string code)
    {
        Assert.True(DomainErrorFields.IsClassified(code));
        Assert.Null(DomainErrorFields.FieldOf(code));
    }

    [Fact]
    public void AnUnknownKey_IsNotClassified_AndNamesNoField()
    {
        Assert.False(DomainErrorFields.IsClassified("nothing.like_this"));
        Assert.Null(DomainErrorFields.FieldOf("nothing.like_this"));
        Assert.Null(DomainErrorFields.FieldOf(null));
    }
}
