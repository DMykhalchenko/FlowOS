// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.ClassCatalogue;

/// <summary>
/// What the preview shows: the head of one of the two and every class of theirs over the calendar's window, whatever the page filters by (D52-C16c).
/// Exactly one of <see cref="Teacher"/> and <see cref="Space"/> is set.
/// </summary>
public sealed record ClassCataloguePeek(ClassCataloguePeekTeacher? Teacher, ClassCataloguePeekSpace? Space, IReadOnlyList<ClassCatalogueRow> Rows);
