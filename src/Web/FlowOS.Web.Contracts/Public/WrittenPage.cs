// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Application.Queries;

namespace FlowOS.Web.Public;

/// <param name="Author">The name of the teacher or the space, as «‹» says it.</param>
public sealed record WrittenPage(PublicContentPageDto Page, string Author);
