// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// #7505 (DEC-285 items 4-5) — typed input survives a lost circuit: the SHIPPED draft-store.js under Jint with a stub sessionStorage.
/// Not covered: a real browser's sessionStorage (per tab, gone with the tab) and the Blazor restore in OnInitialized — the live pass.
public sealed class DraftStoreTests
{
    private const string Stub = """
        var storage = { data: {}, length: 0,
            getItem: function (k) { return k in this.data ? this.data[k] : null; },
            setItem: function (k, v) { this.data[k] = String(v); this.length = Object.keys(this.data).length; },
            removeItem: function (k) { delete this.data[k]; this.length = Object.keys(this.data).length; },
            key: function (i) { return Object.keys(this.data)[i] || null; } };
        var sessionStorage = storage;
        var listeners = [];
        var document = { addEventListener: function (t, fn) { listeners.push({ t: t, fn: fn }); } };
        var location = { search: '' };
        function field(attrs, value) {
            var f = { value: value, type: attrs.type || 'text', name: attrs.name || '', id: attrs.id || '', attrs: attrs };
            f.getAttribute = function (n) { return n in attrs ? attrs[n] : null; };
            return f;
        }
        function type(f, text) { f.value = text; listeners.forEach(function (l) { l.fn({ isTrusted: true, target: f }); }); }
        """;

    [Fact]
    public void ATypedMessage_IsWrittenAtOnce_AndReadBackForTheSameActor()
    {
        var js = Load();
        js.Execute("var k = flowosDrafts.key('A','inbox','c1'); var f = field({ 'data-draft-key': k }, ''); type(f, 'hello');");
        Assert.Equal("hello", js.Evaluate("flowosDrafts.get(k)").AsString());
        Assert.True(js.Evaluate("flowosDrafts.isProtected(f)").AsBoolean());
    }

    [Fact]
    public void ADraftOfOneAccount_IsNotTheDraftOfAnother()
    {
        var js = Load();
        js.Execute("type(field({ 'data-draft-key': flowosDrafts.key('A','inbox','c1') }, ''), 'secret');");
        Assert.True(js.Evaluate("flowosDrafts.get(flowosDrafts.key('B','inbox','c1')) === null").AsBoolean());
    }

    [Theory]
    [InlineData("{ type: 'password' }")]
    [InlineData("{ autocomplete: 'one-time-code' }")]
    [InlineData("{ autocomplete: 'cc-number' }")]
    [InlineData("{ name: 'cardNumber' }")]
    [InlineData("{ name: 'cvv' }")]
    public void AnExcludedField_NeverReachesStorage_AndIsNotCountedAsProtected(string attrs)
    {
        var js = Load();
        js.Execute($"var a = {attrs}; a['data-draft-key'] = flowosDrafts.key('A','x','y'); var f = field(a, ''); type(f, '123456');");
        Assert.Equal(0, js.Evaluate("storage.length").AsNumber());
        Assert.False(js.Evaluate("flowosDrafts.isProtected(f)").AsBoolean());
    }

    [Fact]
    public void AFieldWithNoDraftKey_IsNeverStored()
    {
        var js = Load();
        js.Execute("var f = field({}, ''); type(f, 'x');");
        Assert.Equal(0, js.Evaluate("storage.length").AsNumber());
    }

    [Fact]
    public void Remove_ClearsTheDraft_OnSending()
    {
        var js = Load();
        js.Execute("var k = flowosDrafts.key('A','inbox','c1'); type(field({ 'data-draft-key': k }, ''), 'hi'); flowosDrafts.remove(k);");
        Assert.True(js.Evaluate("flowosDrafts.get(k) === null").AsBoolean());
    }

    [Fact]
    public void SignOut_ClearsEveryDraft_AndNothingElse()
    {
        var js = Load("?signedOut=1", preset: "storage.setItem('other','keep'); storage.setItem('flowos.draft:A|s|o','x');");
        Assert.Equal(1, js.Evaluate("storage.length").AsNumber());
        Assert.Equal("keep", js.Evaluate("storage.getItem('other')").AsString());
    }

    [Fact]
    public void AStorageThatThrows_IsReportedAsNotWritten_NotAsAnError()
    {
        var js = Load();
        js.Execute("storage.setItem = function () { throw new Error('quota'); };");
        Assert.False(js.Evaluate("flowosDrafts.set(flowosDrafts.key('A','s','o'), 'x', {})").AsBoolean());
    }

    private static Engine Load(string search = "", string preset = "")
    {
        var engine = new Engine();
        engine.Execute(Stub + preset + $"location.search = '{search}';" + ReadShipped());
        return engine;
    }

    private static string ReadShipped()
    {
        const string relative = "src/Web/FlowOS.Web/wwwroot/js/draft-store.js";
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, relative.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(candidate))
                return File.ReadAllText(candidate);

            dir = dir.Parent;
        }

        throw new InvalidOperationException($"could not locate {relative} above {AppContext.BaseDirectory}");
    }
}
