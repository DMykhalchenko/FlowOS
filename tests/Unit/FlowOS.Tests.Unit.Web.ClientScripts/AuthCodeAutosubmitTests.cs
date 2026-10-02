using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// #6913 — the code step's auto-submit, executed as the SHIPPED JavaScript against a minimal DOM stub.
///
/// What this covers: WHEN the form submits (growth to six digits only, once). What it cannot: that a real
/// browser delivers `input` events for autofill — that is the live check.
public sealed class AuthCodeAutosubmitTests
{
    private const string Stub = """
        var listener = null, submits = 0;
        class HTMLInputElement { constructor(v) { this.name = 'Code'; this.value = v || ''; this.form = form; } }
        var form = { id: 'af', dataset: {}, requestSubmit: function () { submits++; } };
        var document = { addEventListener: function (t, fn) { if (t === 'input') listener = fn; } };
        var field = new HTMLInputElement();
        function type(v) { field.value = v; listener({ target: field }); }
        """;

    [Fact]
    public void TypingTheSixthDigit_SubmitsOnce()
    {
        var js = Load();
        js.Execute("type('1');type('12');type('123');type('1234');type('12345');type('123456');");

        Assert.Equal(1, js.Evaluate("submits").AsNumber());
    }

    [Fact]
    public void CorrectingADigitInAFullCode_DoesNotSubmitAgain()
    {
        var js = Load();
        js.Execute("form.dataset = {};type('12345');type('123456');form.dataset = {};type('123457');");

        Assert.Equal(1, js.Evaluate("submits").AsNumber());
    }

    [Fact]
    public void APastedFullCode_SubmitsOnce_EvenIfTheEventRepeats()
    {
        var js = Load();
        js.Execute("type('');type('123456');type('123456');");

        Assert.Equal(1, js.Evaluate("submits").AsNumber());
    }

    [Fact]
    public void FewerThanSixDigits_NeverSubmit()
    {
        var js = Load();
        js.Execute("type('1');type('12345');");

        Assert.Equal(0, js.Evaluate("submits").AsNumber());
    }

    private static Engine Load()
    {
        var engine = new Engine();
        engine.Execute(Stub);
        engine.Execute(File.ReadAllText(Find("src/Web/FlowOS.Web/wwwroot/js/auth-code-autosubmit.js")));
        return engine;
    }

    private static string Find(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, relative.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }

        throw new FileNotFoundException($"{relative} not found above {AppContext.BaseDirectory}");
    }
}
