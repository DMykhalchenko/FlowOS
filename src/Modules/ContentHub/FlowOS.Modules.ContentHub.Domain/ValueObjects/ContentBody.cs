namespace FlowOS.Modules.ContentHub.Domain.ValueObjects;

/// <summary>The rendered body of a content page in a given <see cref="ContentFormat"/>.</summary>
public readonly record struct ContentBody
{
    public const int MaxLength = 100_000;

    public string Value { get; }
    public ContentFormat Format { get; }

    private ContentBody(string value, ContentFormat format)
    {
        Value = value;
        Format = format;
    }

    public static ContentBody Create(string value, ContentFormat format)
    {
        var text = value ?? string.Empty;
        if (text.Length > MaxLength)
            throw new InvalidOperationException("content.body_too_long");

        return new ContentBody(text, format);
    }

    public bool IsEmpty => string.IsNullOrWhiteSpace(Value);
}
