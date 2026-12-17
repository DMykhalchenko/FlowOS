using System.Text.RegularExpressions;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Tests.Architecture.Web;

namespace FlowOS.Tests.Architecture.Payments;

/// <summary>
/// #9159 — the studio's «оплата очікується» item closes on the event that says money landed, and "money landed" is four events
/// (<c>PaymentCompleted</c> is LiqPay only). Only two of the four were subscribed, so an online Monobank payment left the item open
/// on production and nothing failed. Every event a <see cref="SettlesMoneyInAttribute"/> transition raises must have a registered
/// handler under <c>Notifications/ActionItems</c> that closes the item; a fifth transition or a new provider fails here.
///
/// <para>Same sources as <see cref="Booking.RefundOwedCoversEverySettlementOnVoidedOrderEventTests"/>: the expected set is the
/// attribute on the aggregate, the actual one is read from the handlers and counted only when Program.cs registers them.</para>
/// </summary>
public sealed class PaymentAwaitingCoversEverySettlementEventTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly string ActionItemsDir = Path.Combine(RepoRoot, "src/Web/FlowOS.Web/Notifications/ActionItems");

    private static readonly string ProgramFile = Path.Combine(RepoRoot, "src/Web/FlowOS.Web/Program.cs");

    [Fact]
    public void EverySettlementEvent_HasARegisteredPaymentAwaitingCloser()
    {
        var settlementEvents = MoneyTransitionSurface.SettlementEvents(typeof(Payment))
            .Select(e => e[(e.LastIndexOf('.') + 1)..])
            .ToHashSet();

        var closers = RegisteredPaymentAwaitingHandlerEventTypes();

        Assert.Empty(settlementEvents.Except(closers));
    }

    // The guard's own control: an empty census would let the assertion above pass vacuously.
    [Fact]
    public void TheCensus_FindsTheKnownClosers_AndTheOpener()
    {
        var closers = RegisteredPaymentAwaitingHandlerEventTypes();

        Assert.Contains("PaymentCompleted", closers);
        Assert.Contains("PaymentAccepted", closers);
        Assert.Contains("OrderCreated", closers);
    }

    private static HashSet<string> RegisteredPaymentAwaitingHandlerEventTypes()
    {
        var program = WithoutComments(ProgramFile);
        var subscribed = new HashSet<string>();

        foreach (var file in Directory.EnumerateFiles(ActionItemsDir, "*PaymentAwaitingActionItemHandler.cs"))
        {
            var source = File.ReadAllText(file);

            var declaration = Regex.Match(source, @"class (\w+) : ActionItemOutboxHandler<\w+>");
            Assert.True(declaration.Success, $"{Path.GetFileName(file)} declares no ActionItemOutboxHandler.");

            var handler = declaration.Groups[1].Value;
            var eventType = Regex.Match(source, @"EventType => typeof\(([\w.]+)\)\.FullName!");
            Assert.True(eventType.Success, $"{handler} declares no EventType typeof(...) reference.");

            var registered = Regex.IsMatch(program, @"AddScoped<IOutboxEventHandler, [\w.]*\." + handler + @">\(\)");
            Assert.True(registered, $"{handler} exists but Program.cs never registers it — it subscribes to nothing.");

            subscribed.Add(eventType.Groups[1].Value.Split('.')[^1]);
        }

        return subscribed;
    }

    private static string WithoutComments(string path)
    {
        var source = Regex.Replace((path == ProgramFile ? CompositionRootText.Read(RepoRoot) : File.ReadAllText(path)), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

        return string.Join('\n', source.Split('\n').Select(line =>
        {
            var comment = line.IndexOf("//", StringComparison.Ordinal);
            return comment < 0 ? line : line[..comment];
        }));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
