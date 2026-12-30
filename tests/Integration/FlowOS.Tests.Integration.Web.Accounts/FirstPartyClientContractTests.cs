// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Web.Booking;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Seeding;
using FlowOS.Web.Shell;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// net11 3.3 (#11868) — one set of checks, two implementations of the same interfaces: the server's own (resolved from the host) and the HTTP one (talking to that same host with
// a real first-party token, through the real handler pipeline). A check that passes for one and not the other is a place where the shell would behave differently from the web.
[Trait("Category", "RequiresContainer")]
public abstract class FirstPartyClientContractTests
{
    protected sealed record Clients(IStudentBookingClient Bookings, IEventDetailClient Events, IPublicScheduleClient Schedule, IBookedClassClient Booked, IOpenClassClient Open, FlowOS.Web.Feed.INextClassClient Next, IPersonFactsReader People, FlowOS.Web.Notifications.IMyEventsClient Told, PlatformActorId Actor, IAsyncDisposable Host);

    protected abstract Task<Clients> CreateAsync();

    // The bookable stand's student, on a host that also holds the stand's studio and its published classes.
    protected abstract Task<Clients> CreateWithABookableClassAsync();

    // A real booking, end to end through the three clients of the student slice: the studio's public calendar offers a class, the student books it, it is upcoming, and cancelling
    // it takes it out of the upcoming list. The same on the server's clients and on the HTTP ones is what shows the shell sees the web's answers.
    [Fact]
    public async Task ABookedClass_IsUpcoming_AndLeavesTheListWhenItIsCancelled()
    {
        var c = await CreateWithABookableClassAsync();
        await using var _ = c.Host;

        var from = TimeProvider.System.GetUtcNow();
        var (name, slots, _) = await c.Schedule.GetPublicCalendarAsync(DemoBookableStandSlug, from, from.AddDays(10), CancellationToken.None);
        Assert.NotNull(name);
        var slot = slots.First();

        // Not booked yet: the class is offered with what can be done about it; a person who attended nothing is offered no next one (#13836).
        var open = await c.Open.GetAsync(c.Actor, slot.Id, CancellationToken.None);
        Assert.Equal((slot.Id, OpenClassAction.Book), (open!.SlotId, open.Action));
        Assert.Null(await c.Open.GetAsync(c.Actor, Guid.NewGuid(), CancellationToken.None));
        Assert.Null(await c.Next.GetAsync(c.Actor, CancellationToken.None));
        await c.Next.HideAsync(c.Actor, slot.Id, CancellationToken.None);

        // The person's card (#13842): the stand's student has given no name and does not teach.
        var person = await c.People.ReadAsync(c.Actor, CancellationToken.None);
        Assert.Equal(new PersonFacts(string.Empty, person.Initial, Email: DemoBookableStandScenario.StudentEmail), person);
        Assert.NotEmpty(person.Initial);

        // «Події» (#13850): as many new ones as the bell says, and none after all are read.
        Assert.Equal((await c.Told.GetAsync(c.Actor, CancellationToken.None)).Count(e => !e.IsRead), await c.Told.CountNewAsync(c.Actor, CancellationToken.None));
        await c.Told.ReadAllAsync(c.Actor, CancellationToken.None);
        Assert.Equal(0, await c.Told.CountNewAsync(c.Actor, CancellationToken.None));

        Assert.Empty(await c.Bookings.GetUpcomingBookingsAsync(c.Actor, CancellationToken.None));
        Assert.Equal(RegisterOutcome.Booked, await c.Events.RegisterAsync(slot.Id, c.Actor, BookingPayTiming.PayAfter, CancellationToken.None));

        var upcoming = await c.Bookings.GetUpcomingBookingsAsync(c.Actor, CancellationToken.None);
        var booking = Assert.Single(upcoming);
        Assert.Equal(slot.Id, booking.SlotId);

        var booked = await c.Booked.GetAsync(c.Actor, slot.Id, CancellationToken.None);
        Assert.Equal(booking.BookingId, booked!.BookingId);
        Assert.Equal(booking.StartUtc, booked.StartUtc);

        Assert.Equal(CancelOutcome.Cancelled, await c.Events.CancelAsync(slot.Id, booking.BookingId, "student_cancelled", CancellationToken.None));
        Assert.Empty(await c.Bookings.GetUpcomingBookingsAsync(c.Actor, CancellationToken.None));
        Assert.Null(await c.Booked.GetAsync(c.Actor, slot.Id, CancellationToken.None));
    }

    private const string DemoBookableStandSlug = "demo-stand";

    [Fact]
    public async Task APersonWithNoBookings_HasNoUpcomingAndNoHistory()
    {
        var c = await CreateAsync();
        await using var _ = c.Host;

        Assert.Empty(await c.Bookings.GetUpcomingBookingsAsync(c.Actor, CancellationToken.None));
        Assert.Empty(await c.Bookings.GetBookingHistoryAsync(c.Actor, CancellationToken.None));
    }

    [Fact]
    public async Task BookingAClassThatDoesNotExist_IsNotFound()
    {
        var c = await CreateAsync();
        await using var _ = c.Host;

        Assert.Equal(RegisterOutcome.NotFound, await c.Events.RegisterAsync(Guid.NewGuid(), c.Actor, BookingPayTiming.PayAfter, CancellationToken.None));
    }

    [Fact]
    public async Task CancellingABookingThatDoesNotExist_Fails()
    {
        var c = await CreateAsync();
        await using var _ = c.Host;

        Assert.Equal(CancelOutcome.Failed, await c.Events.CancelAsync(Guid.NewGuid(), Guid.NewGuid(), "student_cancelled", CancellationToken.None));
    }

    [Fact]
    public async Task TheCalendarOfAStudioThatDoesNotExist_IsEmptyWithNoTrialOffer()
    {
        var c = await CreateAsync();
        await using var _ = c.Host;

        var (name, slots, trial) = await c.Schedule.GetPublicCalendarAsync("no-such-studio", new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2027, 1, 8, 0, 0, 0, TimeSpan.Zero), CancellationToken.None);

        Assert.Null(name);
        Assert.Empty(slots);
        Assert.False(trial.Enabled);
    }

    public sealed class OnTheServer : FirstPartyClientContractTests
    {
        protected override async Task<Clients> CreateAsync()
        {
            var host = await FirstPartyHost.StartAsync();
            var shell = await FirstPartyApiEndpointTests.SignInAsync(host, host.CreateClient());
            var scope = host.Services.CreateScope();
            var sp = scope.ServiceProvider;
            return new Clients(
                sp.GetRequiredService<IStudentBookingClient>(), sp.GetRequiredService<IEventDetailClient>(), sp.GetRequiredService<IPublicScheduleClient>(), sp.GetRequiredService<IBookedClassClient>(), sp.GetRequiredService<IOpenClassClient>(), sp.GetRequiredService<FlowOS.Web.Feed.INextClassClient>(), sp.GetRequiredService<IPersonFactsReader>(), sp.GetRequiredService<FlowOS.Web.Notifications.IMyEventsClient>(),
                new PlatformActorId(shell.UserId), host);
        }

        protected override async Task<Clients> CreateWithABookableClassAsync()
        {
            var host = await FirstPartyHost.StartWithBookableStandAsync();
            var shell = await FirstPartyApiEndpointTests.SignInAsync(host, host.CreateClient(), DemoBookableStandScenario.StudentEmail);
            var scope = host.Services.CreateScope();
            var sp = scope.ServiceProvider;
            return new Clients(
                sp.GetRequiredService<IStudentBookingClient>(), sp.GetRequiredService<IEventDetailClient>(), sp.GetRequiredService<IPublicScheduleClient>(), sp.GetRequiredService<IBookedClassClient>(), sp.GetRequiredService<IOpenClassClient>(), sp.GetRequiredService<FlowOS.Web.Feed.INextClassClient>(), sp.GetRequiredService<IPersonFactsReader>(), sp.GetRequiredService<FlowOS.Web.Notifications.IMyEventsClient>(),
                new PlatformActorId(shell.UserId), host);
        }
    }

    public sealed class OverHttp : FirstPartyClientContractTests
    {
        protected override async Task<Clients> CreateAsync()
        {
            var host = await FirstPartyHost.StartAsync();
            var shell = await FirstPartyApiEndpointTests.SignInAsync(host, host.CreateClient());
            var store = new Store(new FirstPartyTokens(shell.Access, shell.Refresh, TimeProvider.System.GetUtcNow().AddMinutes(30)));
            var http = FirstPartyHttpPipeline.Create(store, new FirstPartyHttpOptions { BaseAddress = host.Server.BaseAddress }, TimeProvider.System, host.Server.CreateHandler());
            return new Clients(new HttpStudentBookingClient(http), new HttpEventDetailClient(http), new HttpPublicScheduleClient(http), new HttpBookedClassClient(http), new HttpOpenClassClient(http), new HttpNextClassClient(http), new HttpPersonFactsReader(http), new HttpMyEventsClient(http), new PlatformActorId(shell.UserId), host);
        }

        protected override async Task<Clients> CreateWithABookableClassAsync()
        {
            var host = await FirstPartyHost.StartWithBookableStandAsync();
            var shell = await FirstPartyApiEndpointTests.SignInAsync(host, host.CreateClient(), DemoBookableStandScenario.StudentEmail);
            var store = new Store(new FirstPartyTokens(shell.Access, shell.Refresh, TimeProvider.System.GetUtcNow().AddMinutes(30)));
            var http = FirstPartyHttpPipeline.Create(store, new FirstPartyHttpOptions { BaseAddress = host.Server.BaseAddress }, TimeProvider.System, host.Server.CreateHandler());
            return new Clients(new HttpStudentBookingClient(http), new HttpEventDetailClient(http), new HttpPublicScheduleClient(http), new HttpBookedClassClient(http), new HttpOpenClassClient(http), new HttpNextClassClient(http), new HttpPersonFactsReader(http), new HttpMyEventsClient(http), new PlatformActorId(shell.UserId), host);
        }

        private sealed class Store(FirstPartyTokens tokens) : IFirstPartyTokenStore
        {
            private FirstPartyTokens? _tokens = tokens;

            public Task<FirstPartyTokens?> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(_tokens);

            public Task WriteAsync(FirstPartyTokens value, CancellationToken cancellationToken)
            {
                _tokens = value;
                return Task.CompletedTask;
            }

            public Task ClearAsync(CancellationToken cancellationToken)
            {
                _tokens = null;
                return Task.CompletedTask;
            }
        }
    }
}
