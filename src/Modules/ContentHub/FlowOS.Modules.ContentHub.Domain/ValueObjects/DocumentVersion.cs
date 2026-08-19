// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.ContentHub.Domain.ValueObjects;

/// <summary>
/// A legal document's version — a monotonic integer per <see cref="Aggregates.LegalDocumentKind"/>.
/// </summary>
/// <remarks>
/// Deliberately an int rather than a display string like "1.2": a consent record stores the version
/// the user accepted, and the re-prompt rule ("re-prompt on a material version change",
/// docs/ui/blueprints/privacy-consent-legal-ux.md) has to answer *is the accepted version older than
/// the current one*. A string cannot be ordered; an int can. The display form is a rendering concern.
/// </remarks>
public readonly record struct DocumentVersion
{
    public static readonly DocumentVersion Initial = new(1);

    public int Value { get; }

    private DocumentVersion(int value) => Value = value;

    public static DocumentVersion Create(int value)
    {
        if (value < 1)
            throw new InvalidOperationException("legal.version_invalid");

        return new DocumentVersion(value);
    }

    public DocumentVersion Next() => new(Value + 1);

    public override string ToString() => $"v{Value}";
}
