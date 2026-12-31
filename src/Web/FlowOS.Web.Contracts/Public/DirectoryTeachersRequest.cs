// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Public;

/// <summary>A teacher of any of the disciplines is a match; with none named, every teacher.</summary>
public sealed record DirectoryTeachersRequest(IReadOnlyList<string> Disciplines, string? Locality, string? Name, int Take);
