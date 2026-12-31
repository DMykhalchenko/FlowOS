// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Public;

public sealed record DirectoryScheduleRequest(IReadOnlyList<Guid> Teachers, IReadOnlyList<Guid> Spaces);
