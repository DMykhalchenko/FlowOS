using System.Xml.Linq;
using Xunit;

namespace FlowOS.Tests.Component;

// #7158 — «канал» / "channel" is a domain term (IsChannelOpen, RevokeChannel, DEC-153) that people could not
// read: it meant "a way to be notified" in one place and "a teacher's right to your contacts" in another.
// Only the words a person reads changed, so this reads the resource files themselves — a new string that
// brings the word back fails here instead of on a screenshot.
public sealed class NoChannelWordInUserCopyGuardTests
{
    private static readonly string[] Words = ["канал", "channel"];

    // The owner's ruling (2026-11-09, #8318): the ratified boards Integrations and IntegrationsTelegram* write «Канали простору», «Канали · N», «+ Додати канал» for the Telegram
    // announcement groups, so these exact keys may say the word. A new string with the word still fails; adding a key here needs a board that says it.
    private static readonly HashSet<string> AllowedByTheBoards = new(StringComparer.Ordinal)
    {
        "TelegramSettings.ChannelsBlock",
        "TelegramSettings.ChannelsGroup",
        "TelegramSettings.AddChannel",
        "TelegramSettings.AddChannelTitle",
        // #7559: the ratified board PlatformDelivery (operator console) writes the column «Канал», the card row «Канал» and the note
        // «лише тип, канал і стан».
        "PlatformNotifications.ColChannel",
        "PlatformNotifications.FactChannel",
        "PlatformNotifications.PanelNote",
    };

    [Fact]
    public void UserFacingResources_DoNotUseTheChannelWord()
    {
        var dir = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "Resources", "Localization");
        var offenders = Directory.GetFiles(dir, "*.resx")
            .SelectMany(file => XDocument.Load(file).Descendants("data")
                .Where(d => Words.Any(w => ((string?)d.Element("value") ?? string.Empty)
                    .Contains(w, StringComparison.OrdinalIgnoreCase)))
                .Where(d => !AllowedByTheBoards.Contains((string?)d.Attribute("name") ?? string.Empty))
                .Select(d => $"{Path.GetFileName(file)}: {(string?)d.Attribute("name")}"))
            .ToList();

        Assert.True(offenders.Count == 0, "User-facing copy must not say «канал»/channel (#7158):\n" + string.Join("\n", offenders));
    }

    [Fact]
    public void TheCheckCanFail()
        => Assert.Contains(Words, w => "Закрити канал".Contains(w, StringComparison.OrdinalIgnoreCase));

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;
            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }
        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
