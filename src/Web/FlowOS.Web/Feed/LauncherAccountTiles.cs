// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Feed;

// #7053 — the two launcher-sheet tiles that are not feed cells («Профіль», «Зворотній звʼязок»): they left
// the header account menu. Kept out of FeedGroupPolicy on purpose — they are neither ring cells nor
// countable — so LauncherSheet appends them after GridRowsFor. docs/ui/pages/workspace/spec.md → Account tiles.
public static class LauncherAccountTiles
{
    public const string ProfileId = "profile";
    public const string FeedbackId = "feedback";
    public const string FeedbackHref = "/me/feedback";
}
