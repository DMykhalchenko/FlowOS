using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Practitioner.Application.Taxonomy;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

public sealed class DisciplineTaxonomyReaderTests
{
    private static JsonDisciplineTaxonomyReader BuildReader(string json) =>
        JsonDisciplineTaxonomyReader.FromJson(json);

    [Theory]
    [InlineData("psychological-support", "art-therapy", true)]
    [InlineData("rehabilitation", "post-injury", true)]
    [InlineData("movement-body", "yoga", false)]
    public void GetAll_MarksPsychologicalSupportAndPostInjuryAsConfidential(string direction, string family, bool confidential)
    {
        var reader = BuildReader($$"""
            {"version":"t","disciplines":[{"name":"X","element":"Water","direction":"{{direction}}","family":"{{family}}"}]}
            """);

        Assert.Equal(confidential, Assert.Single(reader.GetAll()).Confidential);
    }

    // DEC-452 (#13678)
    [Theory]
    [InlineData("psychological-support", "art-therapy", true)]
    [InlineData("rehabilitation", "post-injury", true)]
    [InlineData("rehabilitation", "back-care", true)]
    [InlineData("first-aid-safety", "first-aid", true)]
    [InlineData("movement-body", "yoga", false)]
    public void GetAll_MarksWhatIsSpokenOfCalmlyAsSensitive(string direction, string family, bool sensitive)
    {
        var reader = BuildReader($$"""
            {"version":"t","disciplines":[{"name":"X","element":"Water","direction":"{{direction}}","family":"{{family}}"}]}
            """);

        Assert.Equal(sensitive, Assert.Single(reader.GetAll()).Sensitive);
    }

    [Fact]
    public void GetAll_CarriesTheSynonyms()
    {
        var reader = BuildReader("""{"version":"v4","disciplines":[{"name":"Vinyasa","element":"Wood","synonyms":["Power yoga"]},{"name":"Yin","element":"Water"}]}""");

        Assert.Equal(["Power yoga"], reader.GetAll()[0].Synonyms);
        Assert.Null(reader.GetAll()[1].Synonyms);
    }

    [Fact]
    public void GetElement_KnownDiscipline_ReturnsCorrectElement()
    {
        var reader = BuildReader(ValidJson);

        var found = reader.TryGetElement("Hatha", out var element);

        Assert.True(found);
        Assert.Equal("Earth", element);
    }

    [Fact]
    public void GetElement_KnownDiscipline_IsCaseInsensitive()
    {
        var reader = BuildReader(ValidJson);

        var found = reader.TryGetElement("hatha", out var element);

        Assert.True(found);
        Assert.Equal("Earth", element);
    }

    [Fact]
    public void GetElement_UnknownDiscipline_ReturnsFalse()
    {
        var reader = BuildReader(ValidJson);

        var found = reader.TryGetElement("Capoeira", out _);

        Assert.False(found);
    }

    [Fact]
    public void GetAll_ReturnsAllEntries()
    {
        var reader = BuildReader(ValidJson);

        var all = reader.GetAll();

        Assert.Equal(3, all.Count);
    }

    [Fact]
    public void FromJson_EmptyDisciplinesList_Throws()
    {
        const string json = """{"version":"v1","disciplines":[]}""";

        Assert.Throws<InvalidOperationException>(() => BuildReader(json));
    }

    [Fact]
    public void FromJson_MissingVersion_Throws()
    {
        const string json = """{"disciplines":[{"name":"Hatha","element":"Earth"}]}""";

        Assert.Throws<InvalidOperationException>(() => BuildReader(json));
    }

    [Fact]
    public void FromJson_UnknownElement_Throws()
    {
        const string json = """{"version":"v1","disciplines":[{"name":"Hatha","element":"Lightning"}]}""";

        var ex = Assert.Throws<InvalidOperationException>(() => BuildReader(json));
        Assert.Contains("Lightning", ex.Message);
    }

    [Fact]
    public void FromJson_BlankDisciplineName_Throws()
    {
        const string json = """{"version":"v1","disciplines":[{"name":"","element":"Earth"}]}""";

        Assert.Throws<InvalidOperationException>(() => BuildReader(json));
    }

    private const string ValidJson = """
        {
          "version": "v1",
          "disciplines": [
            { "name": "Hatha",   "element": "Earth" },
            { "name": "Vinyasa", "element": "Wood"  },
            { "name": "Yin",     "element": "Metal" }
          ]
        }
        """;
}
