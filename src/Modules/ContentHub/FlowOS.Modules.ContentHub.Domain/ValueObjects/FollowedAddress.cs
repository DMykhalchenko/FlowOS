// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.ContentHub.Domain.ValueObjects;

/// <summary>Whether an address an author typed leads somewhere a page may send a person: a page of the site or elsewhere, a phone, a mailbox.</summary>
public static class FollowedAddress
{
    private static readonly string[] s_schemes = ["http", "https", "tel", "mailto"];

    public static bool IsFollowed(string address)
    {
        // A browser drops control characters and the spaces around an address before it reads the scheme.
        var read = string.Concat(address.Where(c => !char.IsControl(c))).Trim();
        var end = read.IndexOfAny([':', '/', '?', '#']);
        return read.Length > 0 && (end < 0 || read[end] != ':' || s_schemes.Contains(read[..end], StringComparer.OrdinalIgnoreCase));
    }
}
