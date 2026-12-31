// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Platform;

namespace FlowOS.Web.Public;

public sealed record DirectorySpaces(IReadOnlyList<StudioDirectoryListItemDto> Rows, bool HasMore)
{
    public static DirectorySpaces None { get; } = new([], false);
}
