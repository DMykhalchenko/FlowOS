using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Memberships;

// Adapts MembershipDto to IEventFeedItem for FlowCard rendering in the admin membership list.
// StudioName carries the membership status; StartUtc/EndUtc span the validity period.
public sealed record MembershipFeedItem(MembershipDto Membership) : IEventFeedItem
{
    Guid IFeedItem.Id                        => Membership.Id;
    string IFeedItem.Title                   => Membership.PlanName;
    DateTimeOffset IFeedItem.FeedTime        => Membership.ValidFrom;
    string? IFeedItem.AccentElement          => null;
    DateTimeOffset IEventFeedItem.StartUtc   => Membership.ValidFrom;
    DateTimeOffset IEventFeedItem.EndUtc     => Membership.ValidUntil;
    string? IEventFeedItem.InstructorName    => null;
    string? IEventFeedItem.InstructorPhotoUrl => null;
    string? IEventFeedItem.StudioPhotoUrl    => null;
    string IEventFeedItem.StudioName         => Membership.Status;
    string? IEventFeedItem.Location          => null;
    int IEventFeedItem.CapacityTotal         => 0;
    int? IEventFeedItem.CapacityBooked       => null;
    Guid? IEventFeedItem.BookingId           => null;
}
