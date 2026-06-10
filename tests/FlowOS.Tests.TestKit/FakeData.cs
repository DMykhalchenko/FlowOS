using Bogus;

namespace FlowOS.Tests.TestKit;

/// <summary>
/// Deterministic, locale-aware fake data for demo/volume seeding and integration tests (Bogus).
/// Construct with a fixed seed for reproducible datasets. Keep this out of domain unit-test
/// assertions — use builders with explicit values there; use <see cref="FakeData"/> for realistic
/// names/emails/slugs/content and bulk generation.
/// </summary>
public sealed class FakeData
{
    private readonly Faker _faker;

    /// <summary>
    /// 
    /// </summary>
    /// <param name="seed">Fixed seed → reproducible output. Default 1337.</param>
    /// <param name="locale">Bogus locale, e.g. "en", "ru", "uk".</param>
    public FakeData(int seed = 1337, string locale = "en")
        => _faker = new Faker(locale) { Random = new Randomizer(seed) };

    public string PersonName() => _faker.Name.FullName();

    public string Email() => _faker.Internet.Email();

    /// <summary>Lowercase hyphenated slug, valid for the FlowOS <c>Slug</c> value object.</summary>
    public string Slug(int words = 3) => _faker.Lorem.Slug(words);

    public string Title() => _faker.Commerce.ProductName();

    public string Bio() => _faker.Lorem.Paragraph();

    /// <summary>A small Markdown document (heading + paragraphs).</summary>
    public string Markdown()
        => $"# {_faker.Lorem.Sentence()}\n\n{_faker.Lorem.Paragraph()}\n\n{_faker.Lorem.Paragraph()}";

    public string StudioName() => $"{_faker.Company.CompanyName()} Studio";

    public int Number(int min, int max) => _faker.Random.Int(min, max);
}
