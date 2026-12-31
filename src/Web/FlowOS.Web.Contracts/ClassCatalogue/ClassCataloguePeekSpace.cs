// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.ClassCatalogue;

/// <summary>The head of a space's preview.</summary>
public sealed record ClassCataloguePeekSpace(
    string Name, string? Street, string? Locality, string? City, string? District, bool HasShelter, bool HasGenerator, string? LogoRef = null);
