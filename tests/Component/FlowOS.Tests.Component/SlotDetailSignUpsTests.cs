// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Security.Claims;
using Bunit;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #10412 (board SlotOwnerAdd) — the host's Розклад sheet lists who is booked, with «+ Додати» in the section header.
// Each assertion that something is ABSENT sits beside a render of the same component where it is present.
public sealed class SlotDetailSignUpsTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Start = new(2099, 1, 5, 10, 0, 0, TimeSpan.Zero);

    private static void InUkrainian(Action body)
    {
        var previous = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        var uk = new CultureInfo("uk");
        CultureInfo.CurrentCulture = uk;
        CultureInfo.CurrentUICulture = uk;
        try
        {
            body();
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = previous;
        }
    }

    private static SignUpEntry Person(string name) => new(Guid.NewGuid(), name, null, null, HasPlatformAccount: true);

    private void UseClients(SignUpListView? signUps)
    {
        Services.AddScoped(_ => Substitute.For<IScheduleAdminClient>());
        var client = Substitute.For<ISignUpListClient>();
        client.GetAsync(Arg.Any<Guid>(), Arg.Any<ClaimsPrincipal>(), Arg.Any<CancellationToken>()).Returns(signUps);
        Services.AddScoped(_ => client);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Render(
        string status = "BookingOpen", string eventType = nameof(ScheduleEventType.Class), bool withAddHandler = true, EventCallback? onAdd = null)
    {
        var slot = new ScheduleSlotDto(Guid.NewGuid(), "Практика", Start, Start.AddHours(1), 12, status, eventType);
        var viewer = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Host")], "test"));
        return Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(viewer)))
            .AddChildContent<SlotDetail>(cps =>
            {
                cps.Add(p => p.Slot, slot).Add(p => p.TenantId, Guid.NewGuid()).Add(p => p.StatusLabel, "Запис відкрито");
                if (withAddHandler)
                    cps.Add(p => p.OnAddParticipant, onAdd ?? EventCallback.Empty);
            }));
    }

    [Fact]
    public void BookedClass_ListsThePeople_ThreeRowsThenTheRest_AndExpandsOnTap()
    {
        InUkrainian(() =>
        {
            UseClients(new SignUpListView([Person("Ірина"), Person("Анна"), Person("Тетяна"), Person("Олена"), Person("Марія")], []));

            var cut = Render();

            cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".sld-signups-row").Count));
            Assert.Equal("Записані", cut.Find(".sld-signups-heading").TextContent.Trim());
            Assert.Equal("Ще 2 записаних", cut.Find(".sld-signups-more").TextContent.Trim());

            cut.Find(".sld-signups-more").Click();

            Assert.Equal(5, cut.FindAll(".sld-signups-row").Count);
            Assert.Empty(cut.FindAll(".sld-signups-more"));
        });
    }

    [Fact]
    public void AddKey_IsInTheHeader_AndHandsTheClassOver()
    {
        InUkrainian(() =>
        {
            UseClients(new SignUpListView([Person("Ірина")], []));
            var raised = 0;

            var cut = Render(onAdd: EventCallback.Factory.Create(this, () => raised++));

            cut.WaitForAssertion(() => Assert.Equal("+ Додати", cut.Find(".sld-signups-head .sld-signups-add").TextContent.Trim()));
            cut.Find(".sld-signups-add").Click();

            Assert.Equal(1, raised);
        });
    }

    [Fact]
    public void EmptyClass_StillOffersTheAddKey_BecauseThatIsWhereTheFirstBookingIsAdded()
    {
        InUkrainian(() =>
        {
            UseClients(new SignUpListView([], []));

            var cut = Render();

            cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sld-signups-add")));
            Assert.Empty(cut.FindAll(".sld-signups-row"));
        });
    }

    [Fact]
    public void WithoutAHandler_TheListIsThere_AndTheAddKeyIsNot()
    {
        InUkrainian(() =>
        {
            UseClients(new SignUpListView([Person("Ірина")], []));

            var cut = Render(withAddHandler: false);

            cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sld-signups-row")));
            Assert.Empty(cut.FindAll(".sld-signups-add"));
        });
    }

    [Fact]
    public void ARefusedRead_DrawsNoSection_NotAnEmptyOne()
    {
        InUkrainian(() =>
        {
            UseClients(null);

            var cut = Render();

            cut.WaitForAssertion(() => Assert.Contains("Практика", cut.Markup));
            Assert.Empty(cut.FindAll(".sld-signups"));
        });
    }

    [Theory]
    [InlineData("Draft", nameof(ScheduleEventType.Class))]
    [InlineData("Cancelled", nameof(ScheduleEventType.Class))]
    [InlineData("BookingOpen", nameof(ScheduleEventType.Individual))]
    public void DraftCancelledAndIndividual_HaveNoSection(string status, string eventType)
    {
        InUkrainian(() =>
        {
            UseClients(new SignUpListView([Person("Ірина")], []));

            var cut = Render(status, eventType);

            cut.WaitForAssertion(() => Assert.Contains("Практика", cut.Markup));
            Assert.Empty(cut.FindAll(".sld-signups"));
        });
    }
}
