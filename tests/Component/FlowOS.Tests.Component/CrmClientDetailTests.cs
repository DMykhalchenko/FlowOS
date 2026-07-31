using FlowOS.Web.Components.Shared;
using FlowOS.Web.CRM;
using Xunit;

namespace FlowOS.Tests.Component;

// #3377 — Редагувати/Деактивувати rendered twice: once here as a "Management actions" body row,
// and again on ClientDetail's nav-dock (component-canon §6b: "Actions live on the dock, never in
// the body"). This card is a detail-sheet-family member and must carry no action buttons of its
// own — only the dock (owned by the hosting ClientDetail) does.
public sealed class CrmClientDetailTests : FlowOSTestContext
{
    [Fact]
    public void DoesNotRenderEditOrInactivateButtons_ForAnActiveClient()
    {
        var cut = Render<CrmClientDetail>(p => p.Add(c => c.Card, MakeCard(status: "Active", isErased: false)));

        Assert.Empty(cut.FindAll(".cc-manage"));
    }

    private static ClientCardModel MakeCard(string status, bool isErased) => new(
        Id: Guid.NewGuid(),
        FirstName: "Марія",
        LastName: "К.",
        Email: "maria@example.com",
        Phone: null,
        Status: status,
        IsErased: isErased,
        IsLinked: false,
        PrivateNote: null,
        TotalBookings: 0,
        ConfirmedBookings: 0,
        LastSeenAt: null,
        ActiveMembership: null,
        RecentActivity: []);
}
