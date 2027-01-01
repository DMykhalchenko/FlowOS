// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Integrations;

/// <summary>A public page on which a visitor of an ad may be asked. It names what its address names; who the owner is, the server decides.</summary>
public abstract record AdPage
{
    private AdPage() { }

    /// <summary>A page of a space: /s/{slug}.</summary>
    public sealed record Space(string Slug) : AdPage;

    /// <summary>A page of a teacher: /p/{slug}.</summary>
    public sealed record Teacher(string Slug) : AdPage;

    /// <summary>The booking of one class: its owner is the class's, a teacher in a rented hall included (DEC-456, rule 1).</summary>
    public sealed record Class(Guid SlotId) : AdPage;
}
