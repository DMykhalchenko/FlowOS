// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.ClassCatalogue;

/// <summary>Whose preview a name in the catalogue opens (D52-C16c). The slug is the one of the page the name links to.</summary>
public sealed record ClassCataloguePeekSubject(ClassCataloguePeekKind Kind, string Slug);
