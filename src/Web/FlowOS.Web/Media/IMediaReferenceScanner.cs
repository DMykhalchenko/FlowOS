// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Media;

/// <summary>
/// Every media key of one scope that some stored row still names, with where it was found (#12136). A key is
/// stored raw in one column and as a <c>/media/{key}</c> URL in another, so the answer comes from the data, not
/// from a list of columns that the next feature would leave behind.
/// </summary>
public interface IMediaReferenceScanner
{
    /// <summary>Keys (lower case) starting with <paramref name="keyPrefix"/>, each with the first place found as
    /// <c>database:schema.table.column</c>. Throws when any database cannot be read: a key that was not looked for
    /// is not an unreferenced key.</summary>
    Task<IReadOnlyDictionary<string, string>> FindReferencedKeysAsync(string keyPrefix, CancellationToken cancellationToken);
}
