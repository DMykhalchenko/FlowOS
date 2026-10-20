using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// D45-V3 (#7649) — the invalid fields of a form in the order they stand on the PAGE, executed as the SHIPPED JavaScript against a minimal DOM stub.
///
/// What this covers: the sort by document position, and that an id not in the document keeps its place at the end. What it cannot: that a real browser's
/// compareDocumentPosition agrees with the stub's — the live check on a form whose block is drawn again does that.
public sealed class FormOrderTests
{
    // Elements with a position on the page; compareDocumentPosition answers the way a browser does (FOLLOWING = 4 when the argument comes after).
    private const string Stub = """
        var Node = { DOCUMENT_POSITION_FOLLOWING: 4, DOCUMENT_POSITION_PRECEDING: 2 };
        var page = {};
        function put(id, position) {
            page[id] = {
                id: id, position: position,
                compareDocumentPosition: function (other) { return other.position > this.position ? 4 : 2; }
            };
        }
        var document = { getElementById: function (id) { return page[id] || null; } };
        function order(ids) { return JSON.stringify(orderByDocument(ids)); }
        """;

    [Fact]
    public void IdsComeBackInTheOrderTheyStandOnThePage_NotTheOrderTheyWereGiven()
    {
        var js = Load();
        js.Execute("put('a', 1); put('b', 2); put('c', 3);");

        Assert.Equal("""["a","b","c"]""", js.Evaluate("order(['c','a','b'])").AsString());
    }

    // The case of the membership plan form: the type block is drawn again between «Назва» and «Ціна», so it registers after «Ціна» but stands before it.
    [Fact]
    public void AFieldDrawnLaterThatStandsEarlier_ComesFirst()
    {
        var js = Load();
        js.Execute("put('name', 1); put('validity', 2); put('price', 3);");

        Assert.Equal("""["name","validity","price"]""", js.Evaluate("order(['name','price','validity'])").AsString());
    }

    [Fact]
    public void AnIdNotInTheDocument_KeepsItsPlaceAtTheEnd_AndDoesNotThrow()
    {
        var js = Load();
        js.Execute("put('a', 1); put('b', 2);");

        Assert.Equal("""["a","b","ghost"]""", js.Evaluate("order(['ghost','b','a'])").AsString());
    }

    [Fact]
    public void NoIds_IsAnEmptyList()
    {
        var js = Load();

        Assert.Equal("[]", js.Evaluate("order([])").AsString());
    }

    [Fact]
    public void TheSameIdTwice_DoesNotBreakTheSort()
    {
        var js = Load();
        js.Execute("put('a', 1); put('b', 2);");

        Assert.Equal("""["a","a","b"]""", js.Evaluate("order(['b','a','a'])").AsString());
    }

    private static Engine Load()
    {
        var engine = new Engine();
        // The shipped file is an ES module; Jint runs it as a script, so its export is made a plain function.
        engine.Execute(Stub + ReadShipped().Replace("export function", "function"));
        return engine;
    }

    private static string ReadShipped()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "src", "Web", "FlowOS.Web", "wwwroot", "js", "form-order.js")))
            dir = Path.GetDirectoryName(dir);

        return File.ReadAllText(Path.Combine(dir ?? throw new FileNotFoundException("repo root not found"), "src", "Web", "FlowOS.Web", "wwwroot", "js", "form-order.js"));
    }
}
