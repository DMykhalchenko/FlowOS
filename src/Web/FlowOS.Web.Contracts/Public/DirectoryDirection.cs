// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Public;

/// <summary>A direction of the discipline catalogue with its own disciplines: `?dir=` narrows both lists by them.</summary>
public sealed record DirectoryDirection(string Key, string NameUk, string NameEn, IReadOnlyList<string> Disciplines);
