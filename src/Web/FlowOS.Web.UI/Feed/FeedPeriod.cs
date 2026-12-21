// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Feed;

// The period scope on a timeline cell's plate, «Сьогодні · Тиждень · Усе» (#6172). It absorbs the
// «Показати минуле» switch (#6140): every segment but All looks FORWARD from «зараз», so hiding the past
// is no longer a separate control. Persisted by NAME in a cookie, never by ordinal — so order here is
// the segment order on screen and nothing else.
public enum FeedPeriod
{
    Today,
    Week,
    All,
}
