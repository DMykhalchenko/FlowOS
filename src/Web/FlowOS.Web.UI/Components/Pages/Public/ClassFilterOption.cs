// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Pages.Public;

/// <summary>
/// One value of a facet of the space's schedule filter, with the number of classes it leaves given the OTHER facets. Two numbers, because
/// the page draws two views at once and CSS picks one: below 1024px the list of the coming days, from 1024px the week or the month.
/// </summary>
/// <param name="Key">The stable key of the value; <c>null</c> is «Усі».</param>
public sealed record ClassFilterOption(string? Key, string Label, int Narrow, int Wide);
