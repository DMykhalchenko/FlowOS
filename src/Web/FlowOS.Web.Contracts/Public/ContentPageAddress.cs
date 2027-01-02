// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Public;

/// <summary>Where a written page stands on the site: <c>/p/{author}/pages/{page}</c> of a teacher, <c>/pages/{author}/{page}</c> of a space.</summary>
public sealed record ContentPageAddress(bool OfTeacher, string Author, string Page)
{
    public string Path => OfTeacher ? $"{AuthorPath}/pages/{Page}" : $"/pages/{Author}/{Page}";

    /// <summary>The page of the one who wrote it, where «‹» leads.</summary>
    public string AuthorPath => $"/{(OfTeacher ? 'p' : 's')}/{Author}";
}
