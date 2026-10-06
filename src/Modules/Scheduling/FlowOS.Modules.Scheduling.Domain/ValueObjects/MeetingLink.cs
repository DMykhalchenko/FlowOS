// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

// #6978 / DEC-163 — the https URL of an online class's external video room (Zoom, Meet, Jitsi…).
//
// The domain cannot resolve DNS, so it refuses every shape that NAMES an internal target — an IP literal
// in any encoding, a single-label host, localhost and the private TLDs — and cannot catch a public
// hostname that resolves to a private address. That gap is acceptable only because FlowOS never fetches,
// unfurls, previews or HEAD-checks the link: only the client's own browser opens it. Adding any
// server-side fetch of this value reopens the gap and needs its own decision.
//
// The value is an access link, not a secret, but it is shown only to confirmed participants and the
// class's host staff, so ToString never prints it (it must not land in a log line by accident).
public readonly record struct MeetingLink
{
    public const int MaxLength = 2048;

    private static readonly string[] PrivateSuffixes =
        [".localhost", ".local", ".internal", ".lan", ".intranet", ".home.arpa"];

    public string Value { get; }

    private MeetingLink(string value) => Value = value;

    public static MeetingLink Create(string? raw)
    {
        var value = raw?.Trim();

        if (string.IsNullOrEmpty(value))
            throw new InvalidOperationException("schedule.meeting_link_invalid");

        if (value.Length > MaxLength)
            throw new InvalidOperationException("schedule.meeting_link_too_long");

        if (value.Any(char.IsControl) || value.Any(char.IsWhiteSpace))
            throw new InvalidOperationException("schedule.meeting_link_invalid");

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || uri.UserInfo.Length > 0
            || !uri.IsDefaultPort
            || uri.HostNameType != UriHostNameType.Dns)
            throw new InvalidOperationException("schedule.meeting_link_invalid");

        var host = uri.IdnHost.TrimEnd('.').ToLowerInvariant();

        // A trailing dot makes .NET classify "127.0.0.1." as a DNS name, while a browser still reads it as an
        // IPv4 address — so the IP-literal rule above must be re-applied to the trimmed host, and a host whose
        // last label is numeric (any dotted-number form a browser would parse as IPv4) is refused outright.
        if (!host.Contains('.')
            || System.Net.IPAddress.TryParse(host, out _)
            || host[(host.LastIndexOf('.') + 1)..].All(char.IsAsciiDigit)
            || host == "localhost"
            || PrivateSuffixes.Any(host.EndsWith))
            throw new InvalidOperationException("schedule.meeting_link_invalid");

        return new MeetingLink(value);
    }

    public override string ToString() => nameof(MeetingLink);
}
