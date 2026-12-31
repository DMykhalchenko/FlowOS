// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.ClassCatalogue;

/// <summary>The head of a teacher's preview.</summary>
public sealed record ClassCataloguePeekTeacher(
    string Name, string? City, int? Years, IReadOnlyList<string> Disciplines, bool Online, IReadOnlyList<ClassCataloguePeekDistrict> Districts, string? PhotoRef = null);
