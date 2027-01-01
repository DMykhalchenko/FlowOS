// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Help;

public interface IHelpLibraryClient
{
    Task<HelpLibrary> ReadAsync(CancellationToken cancellationToken);

    /// <summary>The answer to «Чи допомогла стаття?»: a number by article, with no person behind it.</summary>
    Task VoteAsync(string slug, bool helpful, CancellationToken cancellationToken);
}
