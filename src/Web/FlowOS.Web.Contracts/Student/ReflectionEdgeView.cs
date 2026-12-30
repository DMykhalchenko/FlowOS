// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Web.Student;

/// <summary>
/// One edge the person may still appraise on a finished act, already named for display. <c>Subject</c> is the opaque actor of the teacher, the host or the participant;
/// <c>PhotoSrc</c> is the address the picture is shown from, whole where the reader is not a page of the host.
/// </summary>
public sealed record ReflectionEdgeView(Guid Subject, ActRole EdgeKind, string DisplayName, string About, string? PhotoSrc = null);
