using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Platform;

/// <summary>
/// #3883 — every privacy event must reach a REGISTERED subscriber.
///
/// <para>The drainer marks an event type with no subscriber as handled-with-no-subscriber, deliberately
/// and silently. That is the right default for the log as a whole and exactly wrong here: for four
/// releases a person could ask FlowOS to delete their account and the request notified nobody at either
/// end, while every surface reported success and every test stayed green. Nothing failed, which is the
/// whole difficulty — the absence of a consumer has no symptom.</para>
///
/// <para><b>The surface, not a list of names.</b> The event set is derived from
/// <c>PrivacyRequestEvents.cs</c>, so a FIFTH privacy event fails this test on the commit that declares
/// it, whoever writes it and whatever they name it — rather than being discovered by a person who did not
/// receive an email they were never told to expect.</para>
/// </summary>
public sealed class PrivacyEventsReachSomebodyTests
{
    private const string EventsNamespace = "FlowOS.Modules.Platform.Domain.Privacy.";

    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly string EventsFile = Path.Combine(
        RepoRoot, "src/Modules/Platform/FlowOS.Modules.Platform.Domain/Privacy/PrivacyRequestEvents.cs");

    private static readonly string AggregateFile = Path.Combine(
        RepoRoot, "src/Modules/Platform/FlowOS.Modules.Platform.Domain/Privacy/PrivacyRequest.cs");

    private static readonly string WebPrivacyDir = Path.Combine(RepoRoot, "src/Web/FlowOS.Web/Privacy");

    private static readonly string ProgramFile = Path.Combine(RepoRoot, "src/Web/FlowOS.Web/Program.cs");

    [Fact]
    public void EveryPrivacyEvent_HasARegisteredSubscriber()
    {
        var subscribed = RegisteredPrivacySubscriberEventTypes();

        foreach (var declared in DeclaredPrivacyEvents())
            Assert.Contains(EventsNamespace + declared, subscribed);
    }

    /// <summary>
    /// The declared events are the ones the aggregate actually RAISES. Without this, a record left in the
    /// file after its last caller was deleted would demand a consumer for an event nobody can emit — and
    /// the honest fix for that is deleting the record, not writing a handler.
    /// </summary>
    [Fact]
    public void EveryDeclaredPrivacyEvent_IsRaisedByTheAggregate()
    {
        var aggregate = File.ReadAllText(AggregateFile);

        foreach (var declared in DeclaredPrivacyEvents())
            Assert.Matches(@"new " + declared + @"\(", aggregate);
    }

    /// <summary>
    /// The guard's own control, in both directions: a parse that silently matched nothing would let the
    /// assertions above pass vacuously and keep passing through the very defect they exist for.
    /// </summary>
    [Fact]
    public void TheEventParse_FindsTheKnownPrivacyEvents_AndNothingItShouldNot()
    {
        var declared = DeclaredPrivacyEvents();

        Assert.Contains("DataExportRequested", declared);
        Assert.Contains("AccountDeletionRequested", declared);
        Assert.Contains("PrivacyRequestCompleted", declared);
        Assert.Contains("PrivacyRequestRejected", declared);

        // A name of the right SHAPE that this file does not declare. Without it, a regex that matched every
        // word in the file would satisfy the assertions above and prove nothing.
        Assert.DoesNotContain("PrivacyRequestWithdrawn", declared);
    }

    /// <summary>
    /// The same control for the subscriber half — proved by a name no handler declares. "Found no
    /// subscribers" and "found every subscriber" look identical to an assertion phrased only as
    /// <c>Contains</c>.
    /// </summary>
    /// <remarks>
    /// It asserted that EVERY subscriber in this folder reads a privacy event, and that was true until
    /// #4619: the automated export path is discharged by the NOTIFICATIONS module's own delivery verdict,
    /// so two of the handlers here subscribe to <c>NotificationSent</c>/<c>NotificationFailed</c>. That is
    /// the composition root doing its job, not a violation — the folder groups by the FEATURE, and the
    /// events it reacts to were never all going to come from one module. What the control is actually for
    /// survives unchanged: that the parse read real, namespace-qualified type names rather than matching
    /// nothing (or matching every word in the file), and that the privacy events are among them.
    /// </remarks>
    [Fact]
    public void TheSubscriberParse_ReadsRealEventTypes()
    {
        var subscribed = RegisteredPrivacySubscriberEventTypes();

        Assert.NotEmpty(subscribed);
        Assert.All(subscribed, e => Assert.StartsWith("FlowOS.Modules.", e, StringComparison.Ordinal));
        Assert.Contains(subscribed, e => e.StartsWith(EventsNamespace, StringComparison.Ordinal));
        Assert.DoesNotContain(EventsNamespace + "PrivacyRequestWithdrawn", subscribed);
    }

    private static HashSet<string> DeclaredPrivacyEvents()
    {
        var events = File.ReadAllText(EventsFile);

        return Regex.Matches(events, @"public sealed record (\w+)\(")
            .Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// The event types actually SUBSCRIBED — read from each handler in the Web privacy folder, and counted
    /// only when Program.cs registers it. An unregistered handler is not a subscriber, however complete it
    /// looks in the folder.
    /// </summary>
    private static HashSet<string> RegisteredPrivacySubscriberEventTypes()
    {
        var program = ProgramWithoutComments();
        var subscribed = new HashSet<string>(StringComparer.Ordinal);

        foreach (var file in Directory.EnumerateFiles(WebPrivacyDir, "*.cs"))
        {
            var source = File.ReadAllText(file);

            // #4632 replaced the hand-typed string literal with typeof(X).FullName! for compile-time
            // safety; this regex reads the typeof(...) argument instead of a quoted string.
            var eventType = Regex.Match(source, @"EventType => typeof\(([\w.]+)\)\.FullName!");
            if (!eventType.Success)
                continue;

            var declaration = Regex.Match(source, @"class (\w+)");
            Assert.True(declaration.Success, $"{Path.GetFileName(file)} declares an EventType outside a class.");

            var handler = declaration.Groups[1].Value;
            var registered = Regex.IsMatch(
                program, @"AddScoped<IOutboxEventHandler, [\w.]*\." + handler + @">\(\)");

            Assert.True(registered, $"{handler} exists but Program.cs never registers it — it subscribes to nothing.");

            subscribed.Add(eventType.Groups[1].Value);
        }

        return subscribed;
    }

    /// <summary>
    /// Program.cs with comments removed, because a COMMENTED-OUT registration is not a registration and a
    /// regex over raw text cannot tell the difference. Truncating at <c>//</c> can only ever hide a real
    /// registration, never invent one, so the worst this can do is fail loudly.
    /// </summary>
    private static string ProgramWithoutComments()
    {
        var source = Regex.Replace(File.ReadAllText(ProgramFile), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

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
