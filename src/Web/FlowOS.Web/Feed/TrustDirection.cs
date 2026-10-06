// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Feed;

// Довіра is shown as direction only, never a number, score or star rating (page-canon §5a/§8a). The
// resx key («TrustLedger.Direction.<member>») derives from the member name, so a new member needs only its
// resource entry.
public enum TrustDirection
{
    Strengthened,
    Weakened,
    Neutral,
}
