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

    // #7361 — «Знайти зал», the Викладання tile of a person with a teacher facet. Appended by LauncherSheet like the two above, but BEFORE them:
    // it belongs to the teaching flow, the account tiles stay the last two. docs/ui/pages/workspace/spec.md → «Знайти зал».
    public const string FindHallId = "find-hall";
    public const string FindHallHref = "/practitioner/find-hall";
}
