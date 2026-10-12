// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Presentation;

public sealed record ProfileNetwork(string Key, string Name);

// #7380 — the links a studio pastes into a social profile: its public page, tagged so a visit says which
// network brought it. The same medium and campaign on every studio so reports compare; the page reads
// utm_* on landing (flowosAttribution), so the tag needs nothing else.
public static class ProfileLinks
{
    public const string Medium = "social";
    public const string Campaign = "profile";

    public static IReadOnlyList<ProfileNetwork> Networks { get; } =
    [
        new("instagram", "Instagram"),
        new("facebook", "Facebook"),
        new("telegram", "Telegram"),
        new("tiktok", "TikTok"),
        new("whatsapp", "WhatsApp"),
    ];

    public static string For(string origin, string slug, ProfileNetwork network) =>
        $"{origin}/s/{Uri.EscapeDataString(slug)}?utm_source={network.Key}&utm_medium={Medium}&utm_campaign={Campaign}";
}
