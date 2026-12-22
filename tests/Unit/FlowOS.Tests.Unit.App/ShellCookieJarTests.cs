// SPDX-License-Identifier: Apache-2.0
using Xunit;
using FlowOS.App.PlatformServices;

namespace FlowOS.Tests.Unit.App;

public sealed class ShellCookieJarTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AValueReadsBackWhatWasSet()
    {
        var jar = new ShellCookieJar(new DictionaryStore(), new FixedClock(Start));

        jar.Set("intent", "teacher", null);

        Assert.Equal("teacher", jar.Get("intent"));
    }

    [Fact]
    public void AValueNeverSet_ReadsAsAbsent() =>
        Assert.Null(new ShellCookieJar(new DictionaryStore(), new FixedClock(Start)).Get("intent"));

    [Fact]
    public void AValueWithoutMaxAge_StaysForever()
    {
        var clock = new FixedClock(Start);
        var jar = new ShellCookieJar(new DictionaryStore(), clock);
        jar.Set("intent", "teacher", null);

        clock.Now = Start.AddDays(400);

        Assert.Equal("teacher", jar.Get("intent"));
    }

    [Fact]
    public void AValueIsReadableUntilItsMaxAge_AndAbsentFromThen()
    {
        var clock = new FixedClock(Start);
        var jar = new ShellCookieJar(new DictionaryStore(), clock);
        jar.Set("code", "123", TimeSpan.FromMinutes(10));

        clock.Now = Start.AddMinutes(9);
        Assert.Equal("123", jar.Get("code"));

        clock.Now = Start.AddMinutes(10);
        Assert.Null(jar.Get("code"));
    }

    [Fact]
    public void AnExpiredValue_IsDroppedOnTheRead_AndSoIsItsName()
    {
        var clock = new FixedClock(Start);
        var jar = new ShellCookieJar(new DictionaryStore(), clock);
        jar.Set("code-step", "x", TimeSpan.FromMinutes(1));
        clock.Now = Start.AddMinutes(2);

        Assert.False(jar.HasWithPrefix("code-"));
        Assert.Null(jar.Get("code-step"));
    }

    [Fact]
    public void SettingAgainWithoutMaxAge_ClearsTheEarlierExpiry()
    {
        var clock = new FixedClock(Start);
        var jar = new ShellCookieJar(new DictionaryStore(), clock);
        jar.Set("intent", "a", TimeSpan.FromMinutes(1));
        jar.Set("intent", "b", null);

        clock.Now = Start.AddHours(1);

        Assert.Equal("b", jar.Get("intent"));
    }

    [Fact]
    public void Remove_DropsTheValue_AndTheNameLeavesThePrefixQuery()
    {
        var jar = new ShellCookieJar(new DictionaryStore(), new FixedClock(Start));
        jar.Set("chunk-1", "a", null);
        jar.Set("chunk-2", "b", null);

        jar.Remove("chunk-1");

        Assert.Null(jar.Get("chunk-1"));
        Assert.True(jar.HasWithPrefix("chunk-"));
        jar.Remove("chunk-2");
        Assert.False(jar.HasWithPrefix("chunk-"));
    }

    [Fact]
    public void ThePrefixQuery_MatchesTheStartOfAName_NotItsMiddle()
    {
        var jar = new ShellCookieJar(new DictionaryStore(), new FixedClock(Start));
        jar.Set("a-chunk", "x", null);

        Assert.False(jar.HasWithPrefix("chunk"));
        Assert.True(jar.HasWithPrefix("a-"));
    }

    private sealed class DictionaryStore : IShellKeyValueStore
    {
        private readonly Dictionary<string, string> _values = [];

        public string? Get(string key) => _values.GetValueOrDefault(key);

        public void Set(string key, string value) => _values[key] = value;

        public void Remove(string key) => _values.Remove(key);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
