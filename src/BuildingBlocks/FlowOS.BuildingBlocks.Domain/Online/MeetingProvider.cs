// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Online;

// DEC-232 item 2 — the recognised platform of a MeetingLink, DERIVED from the validated link's host and never
// stored (like PresenceEvidence). Display only: it never accepts or refuses a link (DEC-163 item 2 stands), and
// FlowOS still never fetches or unfurls the link. Not persisted, so this is an ordinary enum with no ordinal
// contract — values may be reordered freely.
public enum MeetingProvider
{
    Zoom,
    GoogleMeet,
    Teams,
    YouTube,
    Other,
}
