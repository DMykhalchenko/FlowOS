// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.App.PlatformServices;

// What the web keeps in a cookie across a redirect (IClientStorage writes it, IRequestContext reads it), kept on the device instead. The values are the short,
// non-secret ones the web holds in plain cookies; a token is not one of them (3.6 puts it in SecureStorage, which has no synchronous API and so cannot sit
// behind TrySet). A value past its MaxAge reads as absent and is dropped on the read. The cookie's Path means nothing here: the shell is one origin.
public sealed class ShellCookieJar(IShellKeyValueStore store, TimeProvider clock)
{
    private const string ValuePrefix = "flowos.cookie.v.";
    private const string UntilPrefix = "flowos.cookie.u.";
    private const string NamesKey = "flowos.cookie.names";
    private const char Separator = '\n';

    public void Set(string name, string value, TimeSpan? maxAge)
    {
        store.Set(ValuePrefix + name, value);
        if (maxAge is { } age)
            store.Set(UntilPrefix + name, (clock.GetUtcNow() + age).UtcTicks.ToString(System.Globalization.CultureInfo.InvariantCulture));
        else
            store.Remove(UntilPrefix + name);

        var names = Names();
        if (!names.Contains(name))
        {
            names.Add(name);
            store.Set(NamesKey, string.Join(Separator, names));
        }
    }

    public string? Get(string name)
    {
        var value = store.Get(ValuePrefix + name);
        if (value is null)
            return null;

        if (IsExpired(name))
        {
            Remove(name);
            return null;
        }

        return value;
    }

    public bool HasWithPrefix(string prefix) => Names().Any(n => n.StartsWith(prefix, StringComparison.Ordinal) && Get(n) is not null);

    public void Remove(string name)
    {
        store.Remove(ValuePrefix + name);
        store.Remove(UntilPrefix + name);
        var names = Names();
        if (names.Remove(name))
            store.Set(NamesKey, string.Join(Separator, names));
    }

    private bool IsExpired(string name) =>
        store.Get(UntilPrefix + name) is { } until
        && long.TryParse(until, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var ticks)
        && clock.GetUtcNow().UtcTicks >= ticks;

    private List<string> Names() =>
        store.Get(NamesKey) is { Length: > 0 } joined ? [.. joined.Split(Separator)] : [];
}
