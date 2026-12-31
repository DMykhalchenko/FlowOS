// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Application.Queries;

namespace FlowOS.Web.Public;

/// <summary>The faces are kept by the person's id; one that is missing has no photo.</summary>
public sealed record DirectoryTeachers(IReadOnlyList<PractitionerSearchResultReadModel> Rows, IReadOnlyDictionary<Guid, string> Faces, bool HasMore)
{
    public static DirectoryTeachers None { get; } = new([], new Dictionary<Guid, string>(), false);
}
