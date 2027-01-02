// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Feedback;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// What the token's person books, owes, buys and shares.
[Trait("Category", "RequiresContainer")]
public sealed class FirstPartyApiBookingTests : FirstPartyApiEndpointTests
{
    [Fact]
    public async Task Booking_NeedsASlot_AndAnUnknownSlotIsNotFound()
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, "/api/me/bookings", ann.Access, "{}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, "/api/me/bookings", ann.Access, "not json")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await PostJsonAsync(client, "/api/me/bookings", ann.Access, $"{{\"slot_id\":\"{Guid.NewGuid()}\"}}")).StatusCode);
        // #14075 — the hall or online is one of two words; anything else is refused before the class is read.
        Assert.Equal(HttpStatusCode.BadRequest,
            (await PostJsonAsync(client, "/api/me/bookings", ann.Access, $"{{\"slot_id\":\"{Guid.NewGuid()}\",\"attendance\":\"1\"}}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await PostJsonAsync(client, "/api/me/bookings", ann.Access, $"{{\"slot_id\":\"{Guid.NewGuid()}\",\"attendance\":\"Online\"}}")).StatusCode);
    }

    // #13817 — the app's row says «Оплатіть до …» from this answer. The order is made by the host's own outbox worker, so the test waits for it, as the app would on a refresh.
    [Fact]
    public async Task TheBookings_SayWhatIsOwed_AndByWhen()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        using var calendar = await Json(await SendAsync(client, "GET", "/api/me/studios/demo-stand/classes", student.Access));
        var slotId = calendar.RootElement.GetProperty("slots").EnumerateArray().First().GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $"{{\"slot_id\":\"{slotId}\"}}")).StatusCode);

        var (mark, due) = (string.Empty, 0L);
        for (var i = 0; i < 60 && mark != "AwaitingPayment"; i++)
        {
            using var list = await Json(await SendAsync(client, "GET", "/api/me/bookings", student.Access));
            var payment = Assert.Single(list.RootElement.EnumerateArray().ToList()).GetProperty("payment");
            mark = payment.GetProperty("mark").GetString()!;
            if (payment.GetProperty("dueKopecks") is { ValueKind: JsonValueKind.Number } owed)
                due = owed.GetInt64();
            if (mark != "AwaitingPayment")
                await Task.Delay(500);
        }

        Assert.Equal("AwaitingPayment", mark);
        Assert.True(due > 0);

        using var history = await Json(await SendAsync(client, "GET", "/api/me/bookings/history", student.Access));
        Assert.All(history.RootElement.EnumerateArray().ToList(), b => Assert.Equal(JsonValueKind.Null, b.GetProperty("payment").ValueKind));
    }

    // #14075 — the app books a hybrid class online, and the booking keeps that choice.
    [Fact]
    public async Task AHybridClass_IsBookedForTheChosenWayOfAttending()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        using var calendar = await Json(await SendAsync(client, "GET", "/api/me/studios/demo-stand/classes", student.Access));
        var slotId = calendar.RootElement.GetProperty("slots").EnumerateArray().First().GetProperty("id").GetGuid();
        using (var scope = factory.Services.CreateScope())
        {
            var schedule = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Scheduling.Infrastructure.Persistence.SchedulingDbContext>();
            Assert.Equal(1, await schedule.Database.ExecuteSqlAsync($"UPDATE scheduling.schedule_slots SET format = 'Hybrid', meeting_link = 'https://meet.google.com/abc-defg-hij' WHERE id = {slotId}"));
        }

        Assert.Equal(HttpStatusCode.Created,
            (await PostJsonAsync(client, "/api/me/bookings", student.Access, $"{{\"slot_id\":\"{slotId}\",\"attendance\":\"Online\"}}")).StatusCode);

        using var after = factory.Services.CreateScope();
        var bookings = after.ServiceProvider.GetRequiredService<FlowOS.Modules.Booking.Infrastructure.Persistence.BookingDbContext>();
        var kept = await bookings.Database.SqlQuery<int>($"SELECT attendance_mode AS \"Value\" FROM booking.bookings WHERE slot_id = {slotId}").ToListAsync();
        Assert.Equal([(int)FlowOS.Modules.Booking.Domain.ValueObjects.AttendanceMode.Online], kept);
    }

    // #14075 / DEC-451 — the owner of a shared membership books a class for their child in the app; a person who is not of the membership is refused, and so is another account.
    [Fact]
    public async Task AChildOfTheCallersMembership_IsBookedAndCancelled_AndNobodyElse()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("Release:Memberships:Shared", "true"));
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var stranger = await SignInAsync(factory, client);
        using var calendar = await Json(await SendAsync(client, "GET", "/api/me/studios/demo-stand/classes", student.Access));
        var slotId = calendar.RootElement.GetProperty("slots").EnumerateArray().First().GetProperty("id").GetGuid();
        var path = $"/api/me/classes/{slotId}/family";
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", path, student.Access)).StatusCode);

        var childId = await SeedSharedMembershipAsync(factory, student.UserId);

        using var family = await Json(await SendAsync(client, "GET", path, student.Access));
        Assert.Equal(childId, Assert.Single(family.RootElement.GetProperty("children").EnumerateArray().ToList()).GetProperty("clientId").GetGuid());
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", path, stranger.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, path, student.Access, "{\"children\":[]}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync(client, path, stranger.Access, $"{{\"children\":[\"{childId}\"]}}")).StatusCode);
        // One stranger in the list refuses the whole request: the child is not booked either.
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync(client, path, student.Access, $"{{\"children\":[\"{childId}\",\"{Guid.NewGuid()}\"]}}")).StatusCode);

        using var booked = await Json(await PostJsonAsync(client, path, student.Access, $"{{\"children\":[\"{childId}\"]}}"));
        Assert.Equal(1, booked.RootElement.GetProperty("booked").GetInt32());
        using var again = await Json(await PostJsonAsync(client, path, student.Access, $"{{\"children\":[\"{childId}\"]}}"));
        Assert.Equal(0, again.RootElement.GetProperty("booked").GetInt32());

        using var after = await Json(await SendAsync(client, "GET", path, student.Access));
        var bookingId = Assert.Single(after.RootElement.GetProperty("children").EnumerateArray().ToList()).GetProperty("bookingId").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "DELETE", $"{path}/{bookingId}", stranger.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "DELETE", $"{path}/{Guid.NewGuid()}", student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "DELETE", $"{path}/{bookingId}", student.Access)).StatusCode);
    }

    // #13903 — «Мої оплати» of the app: the payments and the waiting order are the caller's own, and another person cannot cancel the order.
    [Fact]
    public async Task ThePaymentsAndTheOrders_AreTheCallersOwn()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var other = await SignInAsync(factory, client);
        var (space, paymentId, orderId) = await SeedMoneyAsync(factory, student.UserId);

        using (var mine = await Json(await SendAsync(client, "GET", "/api/me/payments", student.Access)))
        {
            var rows = mine.RootElement.GetProperty("months").EnumerateArray().SelectMany(m => m.GetProperty("rows").EnumerateArray());
            var row = Assert.Single(rows, r => r.GetProperty("id").GetGuid() == paymentId);
            Assert.Equal(("Payment", 35_000L, "Paid"), (row.GetProperty("kind").GetString(), row.GetProperty("amountKopecks").GetInt64(), row.GetProperty("status").GetString()));
        }

        using (var orders = await Json(await SendAsync(client, "GET", "/api/me/orders", student.Access)))
            Assert.Equal(orderId, Assert.Single(orders.RootElement.EnumerateArray().ToList()).GetProperty("orderId").GetGuid());

        using (var theirs = await Json(await SendAsync(client, "GET", "/api/me/payments", other.Access)))
            Assert.Empty(theirs.RootElement.GetProperty("months").EnumerateArray());
        using (var theirs = await Json(await SendAsync(client, "GET", "/api/me/orders", other.Access)))
            Assert.Empty(theirs.RootElement.EnumerateArray());

        var path = $"/api/me/orders/{orderId}";
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(client, "DELETE", $"{path}?space={space}", other.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, "DELETE", path, student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, "GET", "/api/me/payments?before=yesterday", student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "DELETE", $"{path}?space={space}", student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(client, "DELETE", $"{path}?space={space}", student.Access)).StatusCode);

        using var after = await Json(await SendAsync(client, "GET", "/api/me/orders", student.Access));
        Assert.Empty(after.RootElement.EnumerateArray());
    }

    // #14101 — the note and the move are of the caller's own booking: another person's token changes nothing, and the classes offered are of the same space.
    [Fact]
    public async Task ABookedClass_TakesANote_AndIsMoved_ByItsPersonOnly()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var other = await SignInAsync(factory, client);
        using var calendar = await Json(await SendAsync(client, "GET", "/api/me/studios/demo-stand/classes", student.Access));
        var slot = calendar.RootElement.GetProperty("slots").EnumerateArray().First().GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $"{{\"slot_id\":\"{slot}\"}}")).StatusCode);
        var path = $"/api/me/classes/{slot}/booking";

        Assert.Equal(HttpStatusCode.NotFound, (await PutJsonAsync(client, path + "/note", other.Access, "{\"note\":\"чужа\"}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PutJsonAsync(client, path + "/note", student.Access, "{}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PutJsonAsync(client, path + "/note", student.Access, JsonSerializer.Serialize(new { note = new string('я', 501) }))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PutJsonAsync(client, path + "/note", student.Access, "{\"note\":\" Болить коліно \"}")).StatusCode);
        using (var mine = await Json(await SendAsync(client, "GET", path, student.Access)))
        {
            Assert.Equal("Болить коліно", mine.RootElement.GetProperty("note").GetString());
            Assert.True(mine.RootElement.GetProperty("canMove").GetBoolean());
        }

        using (var nobody = await Json(await SendAsync(client, "GET", path + "/move", other.Access)))
            Assert.Empty(nobody.RootElement.EnumerateArray());
        using var classes = await Json(await SendAsync(client, "GET", path + "/move", student.Access));
        var to = classes.RootElement.EnumerateArray().First().GetProperty("slotId").GetGuid();
        Assert.NotEqual(slot, to);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, path + "/move", student.Access, "{}")).StatusCode);
        Assert.Equal("NotFound", await MoveAsync(other.Access, to));
        Assert.Equal("NotFound", await MoveAsync(student.Access, Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", path, student.Access)).StatusCode);

        Assert.Equal("Rescheduled", await MoveAsync(student.Access, to));
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", path, student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", $"/api/me/classes/{to}/booking", student.Access)).StatusCode);

        async Task<string?> MoveAsync(string token, Guid target)
        {
            using var answer = await Json(await PostJsonAsync(client, path + "/move", token, $"{{\"toSlotId\":\"{target}\"}}"));
            return answer.RootElement.GetProperty("outcome").GetString();
        }
    }

    // #13825 — the booked sheet's facts are the caller's own: a class they booked is answered, the same class for another person is not, and a cancelled booking is gone.
    [Fact]
    public async Task ABookedClass_IsToldToItsPersonOnly_UntilItIsCancelled()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var other = await SignInAsync(factory, client);
        using var calendar = await Json(await SendAsync(client, "GET", "/api/me/studios/demo-stand/classes", student.Access));
        var slot = calendar.RootElement.GetProperty("slots").EnumerateArray().First();
        var path = $"/api/me/classes/{slot.GetProperty("id").GetGuid()}/booking";

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", path, student.Access)).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var stand = (await scope.ServiceProvider.GetRequiredService<ITenantRepository>().FindBySlugAsync("demo-stand", CancellationToken.None))!;
            var places = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Platform.Application.Places.IPlaceCharacteristicsRepository>();
            var place = await places.GetOrCreateAsync(stand.Id, CancellationToken.None);
            place.SetAmenities([FlowOS.Modules.Platform.Domain.Places.PlaceAmenity.Plain("power.generator")], [], "owner", scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow());
            await places.SaveChangesAsync(CancellationToken.None);
        }

        // #13932 — what the hall has is named in the language asked for, before the booking and after it.
        await AssertTheHallIsNamedInBothLanguagesAsync(path[..^"/booking".Length]);
        // #13836 — before the booking the class itself is answered, and there is nothing to come back to.
        using (var open = await Json(await SendAsync(client, "GET", path[..^"/booking".Length], student.Access)))
            Assert.Equal("Book", open.RootElement.GetProperty("action").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", "/api/me/classes/" + Guid.NewGuid(), student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "GET", "/api/me/next-class", student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "DELETE", "/api/me/next-class/" + Guid.NewGuid(), student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $"{{\"slot_id\":\"{slot.GetProperty("id").GetGuid()}\"}}")).StatusCode);

        // #14041 — «Чим допомогти?» offers the class booked by the token's person, and nothing of it to another.
        using (var choice = await Json(await SendAsync(client, "GET", "/api/me/help/choice", student.Access)))
        {
            Assert.Equal(slot.GetProperty("id").GetGuid(), choice.RootElement.GetProperty("next").GetProperty("slotId").GetGuid());
            Assert.True(choice.RootElement.GetProperty("hasClasses").GetBoolean());
        }
        using (var nobody = await Json(await SendAsync(client, "GET", "/api/me/help/choice", other.Access)))
        {
            Assert.Equal(JsonValueKind.Null, nobody.RootElement.GetProperty("next").ValueKind);
            Assert.False(nobody.RootElement.GetProperty("hasClasses").GetBoolean());
        }

        await AssertTheHallIsNamedInBothLanguagesAsync(path);
        using var mine = await Json(await SendAsync(client, "GET", path, student.Access));
        var booked = mine.RootElement;
        Assert.Equal(slot.GetProperty("id").GetGuid(), booked.GetProperty("slotId").GetGuid());
        Assert.NotEqual(string.Empty, booked.GetProperty("title").GetString());
        Assert.NotEqual(string.Empty, booked.GetProperty("spaceName").GetString());
        Assert.True(booked.GetProperty("freeCancelUntilUtc").GetDateTimeOffset() <= booked.GetProperty("startUtc").GetDateTimeOffset());
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", path, other.Access)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "DELETE", "/api/me/bookings/" + booked.GetProperty("bookingId").GetGuid(), student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", path, student.Access)).StatusCode);

        async Task AssertTheHallIsNamedInBothLanguagesAsync(string address)
        {
            using var uk = await JsonInAsync(client, "uk", address, student.Access);
            using var en = await JsonInAsync(client, "en", address, student.Access);
            var (ukrainian, english) = (uk.RootElement.GetProperty("conditions").EnumerateArray().Single().GetString(), en.RootElement.GetProperty("conditions").EnumerateArray().Single().GetString());
            Assert.Contains(ukrainian!, c => c is >= 'а' and <= 'я');
            Assert.All(english!, c => Assert.True(char.IsAscii(c)));
        }
    }

    // #14003 — a plan paid at the space is bought by its person only, once however often the key is pressed, and a plan is never sold under the name of another space.
    [Fact]
    public async Task APlan_IsBoughtByItsPersonOnly_Once_AndUnderItsOwnSpace()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var other = await SignInAsync(factory, client);
        Guid sold, withdrawn, foreign;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var stand = (await scope.ServiceProvider.GetRequiredService<ITenantRepository>().FindBySlugAsync("demo-stand", CancellationToken.None))!;
            var plans = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Memberships.Infrastructure.Persistence.MembershipsDbContext>();
            var (ours, gone, theirs) = (Plan(stand.Id), Plan(stand.Id), Plan(new TenantId(Guid.NewGuid())));
            gone.Deactivate();
            plans.AddRange(ours, gone, theirs);
            await plans.SaveChangesAsync();
            (sold, withdrawn, foreign) = (ours.Id.Value, gone.Id.Value, theirs.Id.Value);
        }

        static string At(Guid plan) => $"/api/me/studios/demo-stand/plans/{plan}";

        foreach (var nothing in new[] { At(foreign), At(Guid.NewGuid()), $"/api/me/studios/no-such-space/plans/{sold}" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", nothing, student.Access)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "POST", nothing + "/purchase", student.Access)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(client, "POST", At(withdrawn) + "/purchase", student.Access)).StatusCode);

        using (var offer = await Json(await SendAsync(client, "GET", At(sold), student.Access)))
        {
            Assert.Equal(sold, offer.RootElement.GetProperty("plan").GetProperty("id").GetGuid());
            Assert.True(offer.RootElement.GetProperty("acceptsAtTheSpace").GetBoolean());
            Assert.Equal(JsonValueKind.Null, offer.RootElement.GetProperty("attempt").ValueKind);
        }

        Guid bought;
        using (var first = await Json(await SendAsync(client, "POST", At(sold) + "/purchase", student.Access)))
            bought = Attempt(first).GetProperty("purchase").GetProperty("id").GetGuid();
        using (var again = await Json(await SendAsync(client, "POST", At(sold) + "/purchase", student.Access)))
            Assert.Equal(bought, Attempt(again).GetProperty("purchase").GetProperty("id").GetGuid());
        using (var read = await Json(await SendAsync(client, "GET", At(sold), student.Access)))
        {
            Assert.Equal(bought, Attempt(read).GetProperty("purchase").GetProperty("id").GetGuid());
            Assert.Equal("Requested", Attempt(read).GetProperty("purchase").GetProperty("status").GetString());
            Assert.False(Attempt(read).GetProperty("cardBegun").GetBoolean());
        }

        using var theirRead = await Json(await SendAsync(client, "GET", At(sold), other.Access));
        Assert.Equal(JsonValueKind.Null, theirRead.RootElement.GetProperty("attempt").ValueKind);

        static JsonElement Attempt(JsonDocument answer) => answer.RootElement.GetProperty("attempt");

        static FlowOS.Modules.Memberships.Domain.Aggregates.MembershipPlan Plan(TenantId tenant) =>
            FlowOS.Modules.Memberships.Domain.Aggregates.MembershipPlan.Create(tenant, "Абонемент 8", 8, false, 30, 240_000);
    }

    // #14019 — the shelf is what anybody sees, an order is the token's person's own and is one however often it is sent, and a space that is closed or another's product gives nothing.
    [Fact]
    public async Task TheShopOfASpace_IsRead_AndOrderedFrom_ByTheTokensPersonOnly_Once()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("Release:Platform:ProLimits", "true"));
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var other = await SignInAsync(factory, client);
        Guid mat, foreign;
        TenantId stand;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            stand = (await scope.ServiceProvider.GetRequiredService<ITenantRepository>().FindBySlugAsync("demo-stand", CancellationToken.None))!.Id;
            var shop = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Shop.Infrastructure.Persistence.ShopDbContext>();
            var ours = FlowOS.Modules.Shop.Domain.Aggregates.Product.Create(stand, "Килимок", "Equipment", 85_000, 3);
            var theirs = FlowOS.Modules.Shop.Domain.Aggregates.Product.Create(new TenantId(Guid.NewGuid()), "Чужий", "Equipment", 85_000, 3);
            shop.AddRange(ours, theirs);
            await shop.SaveChangesAsync();
            (mat, foreign) = (ours.Id.Value, theirs.Id.Value);
        }

        const string Shop = "/api/me/studios/demo-stand/shop";
        foreach (var (method, path) in new[] { ("GET", Shop), ("GET", Shop + "/terms"), ("PUT", $"{Shop}/orders/{Guid.NewGuid()}") })
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path))).StatusCode);

        using (var shelf = await Json(await SendAsync(client, "GET", Shop, student.Access)))
        {
            var product = shelf.RootElement.GetProperty("products").EnumerateArray().Single(p => p.GetProperty("id").GetGuid() == mat);
            Assert.Equal(3, product.GetProperty("stockCount").GetInt32());
            Assert.Equal(JsonValueKind.Null, product.GetProperty("lowStockThreshold").ValueKind);
            Assert.DoesNotContain(shelf.RootElement.GetProperty("products").EnumerateArray(), p => p.GetProperty("id").GetGuid() == foreign);
        }

        var order = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.BadRequest, (await OrderAsync(student.Access, order, mat, 0, 85_000)).StatusCode);
        foreach (var (product, quantity, price) in new[] { (foreign, 1, 85_000), (mat, 4, 85_000), (mat, 1, 1) })
            Assert.Equal(HttpStatusCode.Conflict, (await OrderAsync(student.Access, order, product, quantity, price)).StatusCode);
        for (var press = 0; press < 2; press++)
        {
            using var placed = await Json(await OrderAsync(student.Access, order, mat, 3, 85_000));
            Assert.Equal(255_000, placed.RootElement.GetProperty("placed").GetProperty("totalKopecks").GetInt64());
        }

        Assert.Equal(HttpStatusCode.Conflict, (await OrderAsync(other.Access, order, mat, 3, 85_000)).StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var shop = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Shop.Infrastructure.Persistence.ShopDbContext>();
            var orders = await shop.Orders.AsNoTracking().ToListAsync();
            Assert.Equal(order, Assert.Single(orders, o => o.LineItems.Any(l => l.ProductName == "Килимок")).Id.Value);
            var platform = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Platform.Infrastructure.Persistence.PlatformDbContext>();
            (await platform.Tenants.SingleAsync(t => t.Id == stand)).Suspend("test", "Closed by the test of the shop.", DateTimeOffset.UnixEpoch);
            await platform.SaveChangesAsync();
        }

        foreach (var nothing in new[] { Shop, Shop + "/terms", "/api/me/studios/no-such-space/shop" })
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", nothing, student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await OrderAsync(student.Access, Guid.NewGuid(), mat, 1, 85_000)).StatusCode);

        Task<HttpResponseMessage> OrderAsync(string access, Guid name, Guid product, int quantity, long price)
        {
            var request = new HttpRequestMessage(HttpMethod.Put, $"{Shop}/orders/{name}") { Content = System.Net.Http.Json.JsonContent.Create(new { productId = product, quantity, shownPriceKopecks = price }) };
            request.Headers.Authorization = new("Bearer", access);
            return client.SendAsync(request);
        }
    }

    // #14024 — a gift is activated by the person of the token, once; to anybody else it is then a spent gift, and a code no gift has is told apart from nothing else.
    [Fact]
    public async Task AGift_IsActivatedByThePersonOfTheToken_Once()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var other = await SignInAsync(factory, client);
        var at = "/api/me/gift/" + await SellAGiftAsync(factory);

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, "GET", at, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, "POST", at + "/activation", null)).StatusCode);
        foreach (var nothing in new[] { "/api/me/gift/not-a-code", "/api/me/gift/" + FlowOS.Modules.Memberships.Domain.ValueObjects.GiftCode.New().Value })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", nothing, student.Access)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "POST", nothing + "/activation", student.Access)).StatusCode);
        }

        Assert.Equal("Offer", await ViewAsync("GET", at, student));
        Assert.Equal("Activated", await ViewAsync("POST", at + "/activation", student));
        Assert.Equal("Mine", await ViewAsync("POST", at + "/activation", student));
        Assert.Equal("Mine", await ViewAsync("GET", at, student));
        Assert.Equal("Taken", await ViewAsync("GET", at, other));
        Assert.Equal("Taken", await ViewAsync("POST", at + "/activation", other));

        async Task<string?> ViewAsync(string method, string path, Shell person)
        {
            using var sheet = await Json(await SendAsync(client, method, path, person.Access));
            Assert.Equal("demo-stand", sheet.RootElement.GetProperty("gift").GetProperty("studioSlug").GetString());
            return sheet.RootElement.GetProperty("view").GetString();
        }
    }

    // #14024 — looks and presses spend one count, and past it nothing is said about the code: a gift that exists and one that does not are refused alike.
    [Fact]
    public async Task TooManyGiftLinks_AreRefused_WhetherOrNotTheGiftExists()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("RateLimiting:GiftLink:LookupPerIpPermitLimit", "2"));
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var at = "/api/me/gift/" + await SellAGiftAsync(factory);

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", at, student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "POST", "/api/me/gift/not-a-code/activation", student.Access)).StatusCode);

        foreach (var (method, path) in new[] { ("GET", at), ("POST", at + "/activation"), ("GET", "/api/me/gift/not-a-code") })
        {
            var refused = await SendAsync(client, method, path, student.Access);
            Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
            using var body = await Json(refused);
            Assert.Equal("gift_lookups_spent", body.RootElement.GetProperty("error").GetString());
        }
    }

    // #14077 — the link ties the person of the access token to the teacher, once; to the next one it is an accepted invitation, and the teacher cannot accept their own.
    [Fact]
    public async Task ATeachersInvitation_IsAcceptedByThePersonOfTheToken_Once()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var teacher = await SignInAsync(factory, client);
        var student = await SignInAsync(factory, client);
        var late = await SignInAsync(factory, client);
        var at = "/api/me/invite/" + await InviteAStudentAsync(factory, teacher.UserId);

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, "GET", at, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, "POST", at + "/acceptance", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", "/api/me/invite/nobody-sent-this", student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "POST", "/api/me/invite/nobody-sent-this/acceptance", student.Access)).StatusCode);

        var own = await SendAsync(client, "POST", at + "/acceptance", teacher.Access);
        Assert.Equal((HttpStatusCode.Conflict, "relationships.self_edge_forbidden"), (own.StatusCode, (await Json(own)).RootElement.GetProperty("error").GetString()));

        Assert.Equal(("Pending", false), await StateAsync("GET", at, student));
        Assert.Equal(("Accepted", true), await StateAsync("POST", at + "/acceptance", student));
        Assert.Equal(("Accepted", false), await StateAsync("POST", at + "/acceptance", late));

        await using var scope = factory.Services.CreateAsyncScope();
        var edges = scope.ServiceProvider.GetRequiredService<IEdgeRepository>();
        Assert.NotNull(await edges.FindTeacherEdgeAsync(new PlatformActorId(teacher.UserId), new PlatformActorId(student.UserId), CancellationToken.None));
        Assert.Null(await edges.FindTeacherEdgeAsync(new PlatformActorId(teacher.UserId), new PlatformActorId(late.UserId), CancellationToken.None));

        async Task<(string?, bool)> StateAsync(string method, string path, Shell person)
        {
            using var landing = await Json(await SendAsync(client, method, path, person.Access));
            Assert.Equal("Teacher", landing.RootElement.GetProperty("kind").GetString());
            return (landing.RootElement.GetProperty("state").GetString(), landing.RootElement.GetProperty("byThisPress").GetBoolean());
        }
    }

    // #14077 — looks and presses spend the count of the site's page, and past it nothing is said about the link.
    [Fact]
    public async Task TooManyInvitations_AreRefused_WithoutSayingWhetherTheLinkExists()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("RateLimiting:TeacherInvitation:LookupPerIpPermitLimit", "1"));
        var client = factory.CreateClient();
        var person = await SignInAsync(factory, client);

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", "/api/me/invite/nobody-sent-this", person.Access)).StatusCode);

        foreach (var (method, path) in new[] { ("GET", "/api/me/invite/nobody-sent-this"), ("POST", "/api/me/invite/nobody-sent-this/acceptance") })
        {
            var refused = await SendAsync(client, method, path, person.Access);
            Assert.Equal((HttpStatusCode.TooManyRequests, "invitation_lookups_spent"), (refused.StatusCode, (await Json(refused)).RootElement.GetProperty("error").GetString()));
        }
    }

    // #14033 — a gift is bought by the token's person and read by them only. The stand has no Pro and takes no card, so the payment is refused and the purchase stays unpaid.
    [Fact]
    public async Task AGift_IsToldToItsBuyerOnly_AndAPlanNotSoldAsOneIsRefused()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("Release:Memberships:Gift", "true"));
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var other = await SignInAsync(factory, client);
        Guid plain, gift;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var stand = (await scope.ServiceProvider.GetRequiredService<ITenantRepository>().FindBySlugAsync("demo-stand", CancellationToken.None))!;
            var plans = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Memberships.Infrastructure.Persistence.MembershipsDbContext>();
            var (ordinary, giftable) = (Plan(stand.Id, null), Plan(stand.Id, 6));
            plans.AddRange(ordinary, giftable);
            await plans.SaveChangesAsync();
            (plain, gift) = (ordinary.Id.Value, giftable.Id.Value);
        }

        static string At(Guid plan) => $"/api/me/studios/demo-stand/plans/{plan}/gift";
        const string Words = "{\"recipientName\":\"Оля\",\"wish\":\"Вітаю\"}";

        Assert.Equal("membership.plan_not_giftable", await RefusalAsync(At(plain), Words, HttpStatusCode.Conflict));
        Assert.Equal("gift.recipient_name_invalid", await RefusalAsync(At(gift), "{\"recipientName\":\" \"}", HttpStatusCode.Conflict));
        Assert.Equal("invalid_request", await RefusalAsync(At(gift), "not json", HttpStatusCode.BadRequest));
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, "POST", At(gift), student.Access)).StatusCode);
        Assert.Equal("not_found", await RefusalAsync(At(Guid.NewGuid()), Words, HttpStatusCode.NotFound));
        Assert.Equal("platform.pro_required", await RefusalAsync(At(gift), Words, HttpStatusCode.Conflict));

        Guid bought;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var purchases = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Memberships.Infrastructure.Persistence.MembershipsDbContext>();
            bought = (await purchases.Set<FlowOS.Modules.Memberships.Domain.Aggregates.MembershipPurchase>().ToListAsync()).Single(p => p.PlanId.Value == gift).Id.Value;
        }

        using (var mine = await Json(await SendAsync(client, "GET", $"{At(gift)}/{bought}", student.Access)))
        {
            Assert.Equal("Оля", mine.RootElement.GetProperty("purchase").GetProperty("gift").GetProperty("recipientName").GetString());
            Assert.False(mine.RootElement.GetProperty("cardBegun").GetBoolean());
            Assert.Equal(JsonValueKind.Null, mine.RootElement.GetProperty("code").ValueKind);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", $"{At(gift)}/{bought}", other.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", $"{At(plain)}/{bought}", student.Access)).StatusCode);

        async Task<string?> RefusalAsync(string path, string body, HttpStatusCode status)
        {
            var answer = await PostJsonAsync(client, path, student.Access, body);
            Assert.Equal(status, answer.StatusCode);
            using var read = await Json(answer);
            return read.RootElement.GetProperty("error").GetString();
        }

        static FlowOS.Modules.Memberships.Domain.Aggregates.MembershipPlan Plan(TenantId tenant, int? months) =>
            FlowOS.Modules.Memberships.Domain.Aggregates.MembershipPlan.Create(tenant, "Абонемент 8", 8, false, 30, 240_000, giftValidMonths: months);
    }

    // #14051 — a teacher's plan is ordered by the token's person, once under one name, and told to them only.
    [Theory]
    [InlineData("true")]
    [InlineData("false")]
    public async Task ATeachersGift_IsOrderedOnce_AndToldToItsBuyerOnly(string on)
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("Release:Memberships:TeacherGift", on));
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var teacher = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var other = await SignInAsync(factory, client);
        string slug;
        Guid plain, sold;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var actor = new PlatformActorId(teacher.UserId);
            var people = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Practitioner.Infrastructure.Persistence.PractitionerDbContext>();
            var profile = await people.Set<FlowOS.Modules.Practitioner.Domain.Aggregates.PractitionerProfile>().SingleAsync(p => p.ActorId == actor);
            if (!profile.IsLinkable)
                profile.Activate();
            slug = profile.Slug.Value;
            await people.SaveChangesAsync();

            var plans = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Memberships.Infrastructure.Persistence.MembershipsDbContext>();
            var at = new DateTimeOffset(2027, 1, 4, 9, 0, 0, TimeSpan.Zero);
            var ordinary = FlowOS.Modules.Memberships.Domain.Aggregates.TeacherMembershipPlan.Create(actor, "Пакет", 4, false, 30, 80_000, at);
            var giftable = FlowOS.Modules.Memberships.Domain.Aggregates.TeacherMembershipPlan.Create(actor, "Подарунковий", 4, false, 30, 80_000, at);
            giftable.SetGiftOffer(6, at);
            plans.AddRange(ordinary, giftable);
            await plans.SaveChangesAsync();
            (plain, sold) = (ordinary.Id.Value, giftable.Id.Value);
        }

        string At(Guid plan, string by = "") => $"/api/me/catalogue/teachers/{(by.Length > 0 ? by : slug)}/plans/{plan}/gift";
        const string Words = "{\"recipientName\":\"Оля\",\"wish\":\"Вітаю\"}";
        var order = Guid.CreateVersion7();

        if (on == "false")
        {
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", At(sold), student.Access)).StatusCode);
            Assert.Equal("membership.plan_not_giftable", await RefusalAsync($"{At(sold)}/{order}", Words, student.Access, HttpStatusCode.Conflict));
            return;
        }

        using (var offer = await Json(await SendAsync(client, "GET", At(sold), student.Access)))
        {
            Assert.Equal(teacher.UserId, offer.RootElement.GetProperty("teacherId").GetGuid());
            Assert.Equal(80_000, offer.RootElement.GetProperty("plan").GetProperty("priceKopecks").GetInt64());
            Assert.Equal(JsonValueKind.Null, offer.RootElement.GetProperty("order").ValueKind);
        }

        using (var page = await Json(await SendAsync(client, "GET", $"/api/me/catalogue/teachers/{slug}", student.Access)))
            Assert.Equal(sold, Assert.Single(page.RootElement.GetProperty("gifts").EnumerateArray()).GetProperty("id").GetGuid());

        foreach (var nothing in new[] { At(plain), At(Guid.NewGuid()), At(sold, "nobody-has-this"), $"{At(plain)}/{order}" })
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", nothing, student.Access)).StatusCode);

        Assert.Equal("membership.plan_not_giftable", await RefusalAsync($"{At(plain)}/{order}", Words, student.Access, HttpStatusCode.Conflict));
        Assert.Equal("gift.recipient_name_invalid", await RefusalAsync($"{At(sold)}/{order}", "{\"recipientName\":\" \"}", student.Access, HttpStatusCode.Conflict));
        Assert.Equal("membership.sale_to_self", await RefusalAsync($"{At(sold)}/{order}", Words, teacher.Access, HttpStatusCode.Conflict));
        Assert.Equal("invalid_request", await RefusalAsync($"{At(sold)}/{order}", "not json", student.Access, HttpStatusCode.BadRequest));
        Assert.Equal("invalid_request", await RefusalAsync($"{At(sold)}/{Guid.Empty}", Words, student.Access, HttpStatusCode.BadRequest));
        Assert.Equal("not_found", await RefusalAsync($"{At(sold, "nobody-has-this")}/{order}", Words, student.Access, HttpStatusCode.NotFound));

        for (var press = 0; press < 2; press++)
        {
            var answer = await PutJsonAsync(client, $"{At(sold)}/{order}", student.Access, Words);
            Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
            using var placed = await Json(answer);
            Assert.Equal(order, placed.RootElement.GetProperty("id").GetGuid());
        }

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var stored = await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Memberships.Infrastructure.Persistence.MembershipsDbContext>()
                .Set<FlowOS.Modules.Memberships.Domain.Aggregates.TeacherGiftOrder>().ToListAsync();
            Assert.Equal((order, student.UserId), (Assert.Single(stored).Id.Value, stored[0].Buyer.Value));
        }

        using (var mine = await Json(await SendAsync(client, "GET", $"{At(sold)}/{order}", student.Access)))
        {
            Assert.Equal("Оля", mine.RootElement.GetProperty("order").GetProperty("recipientName").GetString());
            Assert.Equal(JsonValueKind.Null, mine.RootElement.GetProperty("order").GetProperty("giftCode").ValueKind);
        }

        using (var theirs = await Json(await SendAsync(client, "GET", $"{At(sold)}/{order}", other.Access)))
            Assert.Equal(JsonValueKind.Null, theirs.RootElement.GetProperty("order").ValueKind);

        async Task<string?> RefusalAsync(string path, string body, string access, HttpStatusCode status)
        {
            var answer = await PutJsonAsync(client, path, access, body);
            Assert.Equal(status, answer.StatusCode);
            using var read = await Json(answer);
            return read.RootElement.GetProperty("error").GetString();
        }
    }

    // #14071 — the class of a teacher with no space: booked by the token's person in one press, on their list and nobody else's (#14076), and cancelled from there. A draft is no class to book.
    [Fact]
    public async Task AClassWithNoSpace_IsBooked_Listed_AndCancelled()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client);
        var other = await SignInAsync(factory, client);
        var (open, draft) = (await ATeachersClassAsync(factory, published: true), await ATeachersClassAsync(factory, published: false));

        using (var class_ = await Json(await SendAsync(client, "GET", "/api/me/classes/" + open, student.Access)))
            Assert.Equal(("Book", "AtThePlace", "Стрийський парк"), (class_.RootElement.GetProperty("action").GetString(), class_.RootElement.GetProperty("payment").GetString(), class_.RootElement.GetProperty("address").GetString()));
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", "/api/me/classes/" + draft, student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $$"""{"slot_id":"{{draft}}"}""")).StatusCode);

        // The second press is told the seat is theirs, and makes no second booking.
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $$"""{"slot_id":"{{open}}"}""")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $$"""{"slot_id":"{{open}}"}""")).StatusCode);

        using var mine = await Json(await SendAsync(client, "GET", "/api/me/bookings", student.Access));
        var row = Assert.Single(mine.RootElement.EnumerateArray().ToList());
        Assert.Equal(open, row.GetProperty("slotId").GetGuid());
        using (var theirs = await Json(await SendAsync(client, "GET", "/api/me/bookings", other.Access)))
            Assert.Equal(0, theirs.RootElement.GetArrayLength());

        var booking = "/api/me/bookings/" + row.GetProperty("bookingId").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "DELETE", booking, other.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "DELETE", booking, student.Access)).StatusCode);
        using var after = await Json(await SendAsync(client, "GET", "/api/me/bookings", student.Access));
        Assert.Equal(0, after.RootElement.GetArrayLength());
    }

    // #14073 — the queue of a full class and the seat held when a place frees up: the token's person's own, once however often it is pressed, and nobody else's to leave or decline.
    [Fact]
    public async Task AFullClass_IsQueuedFor_AndTheSeatHeldIsTakenOrDeclined()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var (holder, other) = (await SignInAsync(factory, client), await SignInAsync(factory, client));
        var slot = await ASpacesClassForOneAsync(factory);
        var (path, book) = ("/api/me/classes/" + slot, $$"""{"slot_id":"{{slot}}"}""");

        // Not full yet, so there is no queue.
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, "POST", path + "/queue", student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "POST", $"/api/me/classes/{Guid.NewGuid()}/queue", student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", holder.Access, book)).StatusCode);

        var entry = await JoinAsync(student.Access, 1);
        Assert.Equal(entry, await JoinAsync(student.Access, 1));
        await JoinAsync(other.Access, 2);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "DELETE", "/api/me/queue/" + entry, other.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "DELETE", "/api/me/queue/" + entry, student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "DELETE", "/api/me/queue/" + entry, student.Access)).StatusCode);
        await JoinAsync(student.Access, 2);

        // The place frees up: it is held for the first in the queue, who declines it, and then for the second, who takes it.
        using (var mine = await Json(await SendAsync(client, "GET", path + "/booking", holder.Access)))
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "DELETE", "/api/me/bookings/" + mine.RootElement.GetProperty("bookingId").GetGuid(), holder.Access)).StatusCode);
        var offered = await OfferAsync(other.Access);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "DELETE", $"{path}/offer/{offered}", student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "DELETE", $"{path}/offer/{offered}", other.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "DELETE", $"{path}/offer/{offered}", other.Access)).StatusCode);

        var held = await OfferAsync(student.Access);
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, book)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, book)).StatusCode);
        // Answered by the booking: there is no offer left to decline or to hand on.
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "DELETE", $"{path}/offer/{held}", student.Access)).StatusCode);
        using var list = await Json(await SendAsync(client, "GET", "/api/me/bookings", student.Access));
        Assert.Single(list.RootElement.EnumerateArray().ToList(), b => b.GetProperty("slotId").GetGuid() == slot);

        async Task<Guid> JoinAsync(string token, int place)
        {
            Assert.Equal(HttpStatusCode.Accepted, (await SendAsync(client, "POST", path + "/queue", token)).StatusCode);
            using var open = await Json(await SendAsync(client, "GET", path, token));
            Assert.Equal("Waiting", open.RootElement.GetProperty("action").GetString());
            var queue = open.RootElement.GetProperty("queue");
            Assert.Equal(place, queue.GetProperty("place").GetInt32());
            return queue.GetProperty("entryId").GetGuid();
        }

        async Task<Guid> OfferAsync(string token)
        {
            // The cancelled booking's event is handed on by the outbox, whose worker does not run in this host.
            await using (var scope = factory.Services.CreateAsyncScope())
                await scope.ServiceProvider.GetRequiredService<FlowOS.BuildingBlocks.Infrastructure.Outbox.OutboxDrainer>().DrainAsync(100, CancellationToken.None);

            using var open = await Json(await SendAsync(client, "GET", path, token));
            Assert.Equal("TakeSeat", open.RootElement.GetProperty("action").GetString());
            return open.RootElement.GetProperty("offer").GetProperty("entryId").GetGuid();
        }
    }

    // #14075 — a hybrid class with no space keeps the way of attending the person picked: online is taken while the hall is full.
    [Fact]
    public async Task AHybridClassWithNoSpace_IsBookedOnline_WhileTheHallIsFull()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client);
        var other = await SignInAsync(factory, client);
        var slotId = await ATeachersClassAsync(factory, published: true);
        using (var scope = factory.Services.CreateScope())
        {
            var schedule = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Scheduling.Infrastructure.Persistence.SchedulingDbContext>();
            Assert.Equal(1, await schedule.Database.ExecuteSqlAsync($"UPDATE scheduling.schedule_slots SET format = 'Hybrid', capacity = 1, meeting_link = 'https://meet.google.com/abc-defg-hij' WHERE id = {slotId}"));
        }

        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", other.Access, $$"""{"slot_id":"{{slotId}}","attendance":"InPerson"}""")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $$"""{"slot_id":"{{slotId}}","attendance":"Online"}""")).StatusCode);

        using var after = factory.Services.CreateScope();
        var bookings = after.ServiceProvider.GetRequiredService<FlowOS.Modules.Booking.Infrastructure.Persistence.BookingDbContext>();
        var kept = await bookings.Database.SqlQuery<int>($"SELECT attendance_mode AS \"Value\" FROM booking.bookings WHERE slot_id = {slotId} ORDER BY attendance_mode").ToListAsync();
        Assert.Equal([(int)FlowOS.Modules.Booking.Domain.ValueObjects.AttendanceMode.InPerson, (int)FlowOS.Modules.Booking.Domain.ValueObjects.AttendanceMode.Online], kept.Order());
    }

    // #13938 — the choice is the token person's, kept whole, and only words of the catalogue get into it. A person with no student profile yet gets one with the first choice.
    [Fact]
    public async Task TheDisciplines_AreReadAndChangedForTheTokensPersonOnly()
    {
        const string path = "/api/me/disciplines";
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);
        var bob = await SignInAsync(factory, client);

        using var before = await Json(await SendAsync(client, "GET", path, ann.Access));
        Assert.Empty(Chosen(before));
        Assert.NotEmpty(before.RootElement.GetProperty("directions").EnumerateArray());
        var keys = before.RootElement.GetProperty("disciplines").EnumerateArray().Select(d => d.GetProperty("key").GetString()!).ToArray();

        Assert.Equal(HttpStatusCode.NoContent, (await SaveAsync(keys[0], keys[1])).StatusCode);
        using (var mine = await Json(await SendAsync(client, "GET", path, ann.Access)))
            Assert.Equal([keys[0], keys[1]], Chosen(mine));
        using (var theirs = await Json(await SendAsync(client, "GET", path, bob.Access)))
            Assert.Empty(Chosen(theirs));

        Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(keys[0], "a word of my own")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PutJsonAsync(client, path, ann.Access, "{}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PutJsonAsync(client, path, ann.Access, "{\"chosen\":[null]}")).StatusCode);
        await RefusedAsync(await SaveAsync(), "student.at_least_one_discipline_required");
        await RefusedAsync(await SaveAsync(keys[..11]), "student.too_many_disciplines");
        using var after = await Json(await SendAsync(client, "GET", path, ann.Access));
        Assert.Equal([keys[0], keys[1]], Chosen(after));

        Task<HttpResponseMessage> SaveAsync(params string[] chosen) => PutJsonAsync(client, path, ann.Access, JsonSerializer.Serialize(new { chosen }));
        static string?[] Chosen(JsonDocument page) => [.. page.RootElement.GetProperty("chosen").EnumerateArray().Select(c => c.GetString())];
        static async Task RefusedAsync(HttpResponseMessage response, string code) =>
            Assert.Equal((HttpStatusCode.Conflict, code), (response.StatusCode, (await Json(response)).RootElement.GetProperty("error").GetString()));
    }

    // #13905 — a membership is read and changed by the people on it, each within their part; for anybody else it does not exist.
    [Fact]
    public async Task ASharedMembership_IsTheOwnersToChange_AMembersToLeave_AndNobodyElses()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("Release:Memberships:Shared", "true"));
        var client = factory.CreateClient();
        var owner = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var member = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var stranger = await SignInAsync(factory, client);
        var (id, memberCard) = await ShareAMembershipAsync(factory, owner.UserId, member.UserId);
        var path = $"/api/me/memberships/{id}";

        using var ownersRow = await Json(await SendAsync(client, "GET", "/api/me/memberships", owner.Access));
        using var membersRow = await Json(await SendAsync(client, "GET", "/api/me/memberships", member.Access));
        using var strangersRow = await Json(await SendAsync(client, "GET", "/api/me/memberships", stranger.Access));
        Assert.True(Row(ownersRow).GetProperty("isOwner").GetBoolean());
        Assert.False(Row(membersRow).GetProperty("isOwner").GetBoolean());
        Assert.Empty(strangersRow.RootElement.EnumerateArray());

        using var people = await Json(await SendAsync(client, "GET", path, owner.Access));
        Assert.Equal(2, people.RootElement.GetProperty("shared").GetProperty("members").GetArrayLength());
        Assert.True(people.RootElement.GetProperty("shared").GetProperty("takesInvites").GetBoolean());
        using var own = await Json(await SendAsync(client, "GET", path, member.Access));
        Assert.Empty(own.RootElement.GetProperty("shared").GetProperty("members").EnumerateArray());
        using var nothing = await Json(await SendAsync(client, "GET", path, stranger.Access));
        Assert.Equal(JsonValueKind.Null, nothing.RootElement.GetProperty("shared").ValueKind);

        // Neither a member nor a stranger gives the membership to others, and a stranger does not touch who is on it.
        foreach (var other in new[] { member.Access, stranger.Access })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "POST", path + "/invites", other)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync(client, path + "/children", other, "{\"name\":\"Марко\"}")).StatusCode);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "DELETE", $"{path}/members/{memberCard}", stranger.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "POST", path + "/leave", stranger.Access)).StatusCode);

        using (var invite = await Json(await SendAsync(client, "POST", path + "/invites", owner.Access)))
            Assert.NotEmpty(invite.RootElement.GetProperty("code").GetString()!);
        foreach (var refused in new[] { "{}", "{\"name\":\" \"}", JsonSerializer.Serialize(new { name = new string('a', 201) }) })
            Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, path + "/children", owner.Access, refused)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PostJsonAsync(client, path + "/children", owner.Access, "{\"name\":\"Марко\"}")).StatusCode);

        // Three seats, three people: the next one is refused with the code of the domain.
        var full = await SendAsync(client, "POST", path + "/invites", owner.Access);
        Assert.Equal((HttpStatusCode.Conflict, "membership.members_full"), (full.StatusCode, (await Json(full)).RootElement.GetProperty("error").GetString()));

        using var withChild = await Json(await SendAsync(client, "GET", path, owner.Access));
        var child = withChild.RootElement.GetProperty("shared").GetProperty("members").EnumerateArray().Single(m => m.GetProperty("isChild").GetBoolean()).GetProperty("clientId").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "DELETE", $"{path}/members/{child}", member.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "DELETE", $"{path}/members/{child}", owner.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "POST", path + "/leave", member.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "POST", path + "/leave", member.Access)).StatusCode);
        using var alone = await Json(await SendAsync(client, "GET", path, owner.Access));
        Assert.Single(alone.RootElement.GetProperty("shared").GetProperty("members").EnumerateArray());

        JsonElement Row(JsonDocument rows) => rows.RootElement.EnumerateArray().Single(r => r.GetProperty("membershipId").GetGuid() == id);
    }

    // #14072 — the link lets in the person of the token, once; to the next one it is a used link, and a code nobody was given is not found.
    [Fact]
    public async Task AnInvitationToAMembership_IsAcceptedByThePersonOfTheToken_Once()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("Release:Memberships:Shared", "true"));
        var client = factory.CreateClient();
        var owner = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var member = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var guest = await SignInAsync(factory, client);
        var late = await SignInAsync(factory, client);
        var (id, _) = await ShareAMembershipAsync(factory, owner.UserId, member.UserId);
        var at = "/api/me/m/" + await InviteAsync(factory, id);

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, "GET", at, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, "POST", at + "/joining", null)).StatusCode);
        foreach (var nothing in new[] { "/api/me/m/not-a-code", "/api/me/m/" + FlowOS.Modules.Memberships.Domain.ValueObjects.GiftCode.New().Value })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", nothing, guest.Access)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "POST", nothing + "/joining", guest.Access)).StatusCode);
        }

        Assert.Equal("AlreadyOn", await StateAsync("GET", at, member));
        Assert.Equal("Offer", await StateAsync("GET", at, guest));
        Assert.Equal("Joined", await StateAsync("POST", at + "/joining", guest));
        Assert.Equal("AlreadyOn", await StateAsync("POST", at + "/joining", guest));
        Assert.Equal("Gone", await StateAsync("GET", at, late));
        Assert.Equal("Gone", await StateAsync("POST", at + "/joining", late));

        Assert.True(await HasItAsync(guest));
        Assert.False(await HasItAsync(late));

        async Task<string?> StateAsync(string method, string path, Shell person)
        {
            using var sheet = await Json(await SendAsync(client, method, path, person.Access));
            Assert.Equal("Сімейний", sheet.RootElement.GetProperty("planName").GetString());
            return sheet.RootElement.GetProperty("state").GetString();
        }

        async Task<bool> HasItAsync(Shell person)
        {
            using var rows = await Json(await SendAsync(client, "GET", "/api/me/memberships", person.Access));
            return rows.RootElement.EnumerateArray().Any(r => r.GetProperty("membershipId").GetGuid() == id);
        }
    }

    // #14072 — with shared memberships off a live link answers as one that never was, and a press adds nobody.
    [Fact]
    public async Task WithSharedMembershipsOff_AnInvitation_IsNotFound()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("Release:Memberships:Shared", "false"));
        var client = factory.CreateClient();
        var owner = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var member = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var guest = await SignInAsync(factory, client);
        var (id, _) = await ShareAMembershipAsync(factory, owner.UserId, member.UserId);
        var at = "/api/me/m/" + await InviteAsync(factory, id);

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", at, guest.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "POST", at + "/joining", guest.Access)).StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Memberships.Infrastructure.Persistence.MembershipsDbContext>();
        Assert.Null((await db.Set<FlowOS.Modules.Memberships.Domain.Aggregates.MembershipInvite>().SingleAsync()).AcceptedAt);
    }

    // #14072 — links of gifts and of invitations spend one count, and past it nothing is said about the code.
    [Fact]
    public async Task AnInvitation_SpendsTheCountOfTheGiftLinks()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("Release:Memberships:Shared", "true"), ("RateLimiting:GiftLink:LookupPerIpPermitLimit", "1"));
        var client = factory.CreateClient();
        var guest = await SignInAsync(factory, client);

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", "/api/me/gift/not-a-code", guest.Access)).StatusCode);

        foreach (var (method, path) in new[] { ("GET", "/api/me/m/not-a-code"), ("POST", "/api/me/m/not-a-code/joining") })
        {
            var refused = await SendAsync(client, method, path, guest.Access);
            Assert.Equal((HttpStatusCode.TooManyRequests, "gift_lookups_spent"), (refused.StatusCode, (await Json(refused)).RootElement.GetProperty("error").GetString()));
        }
    }

    [Fact]
    public async Task CancellingABookingThatIsNotTheCallers_IsNotFound()
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "DELETE", "/api/me/bookings/" + Guid.NewGuid(), ann.Access)).StatusCode);
    }
}
