// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Feed;

// The launcher's destinations that are not feed cells. docs/ui/pages/workspace/spec.md.
public static class LauncherAccountTiles
{
    public const string FeedbackHref = "/me/feedback";

    // #7361 — «Знайти зал», a Викладання row of a person with a practitioner profile.
    public const string FindHallId = "find-hall";
    public const string FindHallHref = "/practitioner/find-hall";
}
