using System.Text.Json;

namespace FlowOS.Tests.Architecture.Web;

// #3864 — guards the SHIPPED catalogue, not the class that validates one.
//
// MessengerTemplateOptionsValidator proves a bad template is rejected; it cannot prove appsettings.json
// contains the right keys, and a key is the whole game here. A notification carries a TemplateKey chosen
// by its handler, and the registry looks that key up VERBATIM: a catalogue keyed on a name no handler
// requests resolves to null, the send is marked failed, and the person is told nothing.
//
// That is not hypothetical — it is the defect TelegramMessageTemplateResolver's own comment records
// (`booking.confirmed` requested, `telegram.booking.confirmed` configured, every tenant silently
// undelivered). The trap repeats here with the opposite spelling: WaitlistPromotedNotificationHandler
// requests `telegram.waitlist.promoted`, WITH the prefix, so the Messenger catalogue must carry that odd
// name rather than the tidy one a reader would write.
public sealed class MessengerTemplateCatalogueGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    // The keys the three dispatching handlers actually request today. Kept as literals on purpose: this
    // guard exists to fail when a key drifts, and reading them from the same place the app does would
    // make it agree with any drift.
    private static readonly string[] RequiredKeys =
    [
        "booking.confirmed",
        "booking.host_notified",
        // #3871 — the cancellation siblings. Their handler requests Email + Telegram only, exactly as
        // booking.host_notified's does, and they are catalogued here for the same reason #3864 catalogued
        // that one: the catalogue is provisioned AHEAD of the transport (#3680), so that switching the
        // channel on is one line in a handler rather than a silent template_not_approved per key.
        "booking.host_cancelled",
        "booking.host_seat_released",
        "telegram.waitlist.promoted",
    ];

    private static readonly HashSet<string> MetaMessageTags =
        ["CONFIRMED_EVENT_UPDATE", "POST_PURCHASE_UPDATE", "ACCOUNT_UPDATE", "HUMAN_AGENT"];

    private static JsonElement Templates()
    {
        using var doc = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(RepoRoot, "src/Web/FlowOS.Web/appsettings.json")));

        Assert.True(
            doc.RootElement.TryGetProperty("Messenger", out var messenger),
            "appsettings.json has no 'Messenger' section, so MessengerTemplateOptions binds an empty "
            + "catalogue and EVERY Messenger notification resolves to no template (#3864).");

        Assert.True(messenger.TryGetProperty("Templates", out var templates), "'Messenger' has no 'Templates'.");
        return templates.Clone();
    }

    [Fact]
    public void EveryKeyADispatchHandlerRequests_IsInTheCatalogue()
    {
        var templates = Templates();
        var configured = templates.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);

        var missing = RequiredKeys.Where(k => !configured.Contains(k)).ToList();

        Assert.True(
            missing.Count == 0,
            "A notification handler requests these TemplateKeys, and the Messenger catalogue does not "
            + "define them — the registry looks keys up verbatim, so each would resolve to null and be "
            + "marked failed with messenger.template_not_approved:\n  " + string.Join("\n  ", missing));
    }

    // The prefix is easy to "tidy up" and impossible to notice afterwards, so it gets its own assertion
    // with its own reason attached.
    [Fact]
    public void WaitlistKeyKeepsItsTelegramPrefix()
    {
        var configured = Templates().EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);

        Assert.True(
            configured.Contains("telegram.waitlist.promoted"),
            "WaitlistPromotedNotificationHandler requests TelegramTemplateKeys.WaitlistPromoted, which is "
            + "'telegram.waitlist.promoted' — the prefix is part of the key, not a namespace to strip. "
            + "NotificationTaxonomy registers it under that name too (renaming it is delivery-affecting).");

        Assert.False(
            configured.Contains("waitlist.promoted"),
            "'waitlist.promoted' is in the catalogue but no handler requests it — an unprefixed twin is "
            + "how the prefixed one quietly stops being maintained.");
    }

    [Fact]
    public void EveryTemplateCarriesARealMetaTagAndAnEnglishFallback()
    {
        foreach (var template in Templates().EnumerateObject())
        {
            var tag = template.Value.GetProperty("MessageTag").GetString();
            Assert.True(
                tag is not null && MetaMessageTags.Contains(tag),
                $"Messenger:Templates:{template.Name}:MessageTag is '{tag}', not one of Meta's Message Tags. "
                + "Meta rejects anything else, and the tag is what carries a message past the 24h window.");

            Assert.True(
                template.Value.GetProperty("Text").TryGetProperty("en", out _),
                $"Messenger:Templates:{template.Name}:Text has no 'en' entry — the last step of the locale "
                + "fallback chain, so any unnamed locale resolves to nothing.");
        }
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;

        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test binary.");
    }
}
