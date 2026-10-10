// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Booking.Domain.ValueObjects;

// ADR-0024 §3 — a site the studio allows to frame its booking widget, held as an ORIGIN:
// `https://host[:port]`, nothing else. The value is interpolated into the `frame-ancestors`
// response header, so the grammar is a security boundary rather than tidiness: anything that is not
// a plain https DNS host is refused here, where it is saved, instead of being escaped where it is read.
public readonly record struct WidgetOrigin
{
    public const string InvalidError = "widget.origin_invalid";

    private const int MaxLength = 253;

    public string Value { get; }

    private WidgetOrigin(string value) => Value = value;

    // Accepts what a person pastes from the address bar (a full URL) and keeps only its origin.
    public static WidgetOrigin Parse(string? raw)
    {
        var text = raw?.Trim() ?? string.Empty;
        if (text.Length == 0 || text.Length > 2048
            || !Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || uri.UserInfo.Length != 0
            || uri.HostNameType != UriHostNameType.Dns)
            throw new InvalidOperationException(InvalidError);

        var host = uri.IdnHost.ToLowerInvariant();
        if (host.Length > MaxLength || !host.Contains('.', StringComparison.Ordinal) || !IsPlainDnsName(host))
            throw new InvalidOperationException(InvalidError);

        return new WidgetOrigin(uri.IsDefaultPort ? $"https://{host}" : $"https://{host}:{uri.Port}");
    }

    // Rehydrates a value this type produced earlier (the persistence path). Never called with user input.
    public static WidgetOrigin FromStored(string value) => new(value);

    private static bool IsPlainDnsName(string host)
    {
        foreach (var label in host.Split('.'))
        {
            if (label.Length is 0 or > 63 || label[0] == '-' || label[^1] == '-')
                return false;
            foreach (var c in label)
            {
                if (c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '-'))
                    return false;
            }
        }

        return true;
    }

    public override string ToString() => Value;
}
