// SPDX-License-Identifier: Apache-2.0
using FlowOS.Tests.Architecture.Web;
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture;

// #12493 (owner 09.12) — a request a person sends that reaches nobody, with no error: the row is stored, the event fires, and no handler has a recipient for THIS shape of it.
// SessionInterestRequested allowed an optional teacher and a studio hint; both handlers acted on the teacher alone, so a request «до студії» was told to no one.
// The addressee of a request-like event (requested, asked, proposed, invited, offered, recommended, sent) that is OPTIONAL is a shape the handlers must each answer, and a new one
// must be added here with the handlers that answer it — so a shape cannot be allowed by the domain and left unanswered by the delivery. The census of 09.12 found these two and no other.
public sealed class RequestAddresseeShapeGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    // event.member -> the handler files (under src/Web) that must name the member, i.e. have a recipient for the shape it allows.
    private static readonly Dictionary<string, string[]> Answered = new()
    {
        ["SessionInterestRequested.PractitionerId"] = ["Notifications/SessionInterestRequestedNotificationHandler.cs", "Notifications/ActionItems/SessionRequestActionItemHandlers.cs"],
        ["SessionInterestRequested.StudioHintId"] = ["Notifications/SessionInterestRequestedNotificationHandler.cs", "Notifications/ActionItems/SessionRequestActionItemHandlers.cs"],
    };

    private static readonly Regex RequestLike = new(@"(Requested|Asked|Proposed|Invited|Offered|Recommended|Sent|Invitation)$", RegexOptions.Compiled);
    private static readonly Regex AddresseeLike = new(@"^(Practitioner|Teacher|Instructor|Host|Addressee|Recipient|Studio|Space)\w*Id$", RegexOptions.Compiled);
    private static readonly Regex Record = new(@"sealed record (\w+)\((.*?)\);", RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex Optional = new(@"[\w<>.]+\?\s+(\w+)\s*[,)=]", RegexOptions.Compiled);

    [Fact]
    public void EveryOptionalAddresseeOfARequestLikeEvent_IsAnsweredByItsHandlers()
    {
        var found = OptionalAddressees().ToList();

        Assert.NotEmpty(found);
        Assert.Contains("SessionInterestRequested.PractitionerId", found); // the control: the scan finds the shape this guard was written for

        var unlisted = found.Except(Answered.Keys).ToList();
        Assert.True(
            unlisted.Count == 0,
            "A request-like event allows an optional addressee that no handler is recorded as answering — a request of that shape would reach nobody, silently (#12493). "
            + "Give each handler a recipient for it and add it to Answered: " + string.Join(", ", unlisted));

        var gone = Answered.Keys.Except(found).ToList();
        Assert.True(gone.Count == 0, "Answered names members that are no longer optional addressees of a request-like event: " + string.Join(", ", gone));
    }

    [Fact]
    public void EveryHandlerRecordedAsAnswering_ReallyNamesTheMember()
    {
        foreach (var (key, files) in Answered)
        {
            var member = key[(key.IndexOf('.') + 1)..];
            foreach (var file in files)
            {
                var path = Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web", file);
                Assert.True(File.Exists(path), $"{file} is recorded as answering {key} and does not exist.");
                Assert.True(File.ReadAllText(path).Contains(member, StringComparison.Ordinal), $"{file} is recorded as answering {key} but never names {member}: that shape reaches nobody.");
            }
        }
    }

    private static IEnumerable<string> OptionalAddressees()
    {
        foreach (var file in WebSources.Enumerate(Path.Combine(RepoRoot, "src", "Modules"), "*.cs", SearchOption.AllDirectories)
                     .Where(f => f.Replace('\\', '/').Contains("/Events/", StringComparison.Ordinal)))
        {
            foreach (Match record in Record.Matches(File.ReadAllText(file)))
            {
                var name = record.Groups[1].Value;
                if (!RequestLike.IsMatch(name))
                    continue;

                foreach (Match parameter in Optional.Matches(record.Groups[2].Value + ")"))
                    if (AddresseeLike.IsMatch(parameter.Groups[1].Value))
                        yield return $"{name}.{parameter.Groups[1].Value}";
            }
        }
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
