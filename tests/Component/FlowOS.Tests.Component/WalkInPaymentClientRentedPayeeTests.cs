// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Payments;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;
using Booking = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #11722 (INV-PAY-040, D52-X48) — the money of a class a practitioner holds in a rented hall is theirs. The boundary is between that renter and everyone the venue puts on the class: the
// hall's host, the class's conductor. Each refusal is asserted by what did NOT happen — no payment written — and the renter's own press is the control that the same fixture can write one.
public sealed class WalkInPaymentClientRentedPayeeTests
{
    private static readonly DateTimeOffset Start = new(2099, 3, 14, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task AHallHostOrAConductor_IsRefusedTheRentersBooking_AndNothingIsWritten(bool host, bool conductor)
    {
        var h = new Harness();
        var other = h.Other(host, conductor);

        var asked = await h.Client.RequestAsync(h.SlotId, h.Subject, other, CancellationToken.None);
        var cash = await h.Client.RecordCashAsync(h.SlotId, h.Subject, other, 30_000, CancellationToken.None);
        var qr = await h.Client.OpenCheckoutAsync(h.SlotId, h.Subject, other, 30_000, "https://example.test", CancellationToken.None);
        var terminal = await h.Client.StartTerminalChargeAsync(h.SlotId, h.Subject, other, 30_000, "https://example.test", CancellationToken.None);

        Assert.All(new[] { asked.ErrorCode, cash.ErrorCode, qr.ErrorCode, terminal.ErrorCode }, code => Assert.Equal(DomainErrorCodes.Payment.ActorNotPayee, code));
        await h.Payments.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheRenter_WhoIsNeitherHostNorConductor_IsOfferedCash_WhateverTheStudioDecidedForItself_AndNotTheStudiosTerminal()
    {
        var h = new Harness(studioTakesCash: false, studioHasTerminal: true);

        var state = await h.Client.RequestAsync(h.SlotId, h.Subject, h.Renter, CancellationToken.None);

        Assert.Equal(WalkInPaymentKind.Payable, state.Kind);
        Assert.Equal(30_000, state.OutstandingKopecks);
        Assert.True(state.CashAccepted);
        Assert.True(state.PractitionerPayee);
        Assert.False(state.HasTerminalRail);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task TheRenter_TakesCashOnHerOwnWord_AndTheStudiosNoCashDoesNotBindHer(bool teachersWord, bool offered)
    {
        var h = new Harness(studioTakesCash: false, renterTakesCash: teachersWord);

        var state = await h.Client.RequestAsync(h.SlotId, h.Subject, h.Renter, CancellationToken.None);

        Assert.Equal(offered, state.CashAccepted);
    }

    // #11704 — a person who booked by the actor route is no studio's client: the renter's step names them from their profile. A step of the studio's own money carries no name.
    [Fact]
    public async Task TheRentersStep_NamesWhoseSeatItIs_AndTheStudiosMoneyDoesNot()
    {
        var h = new Harness();
        var studios = new Harness(orderIsTheStudios: true);

        var theirs = await h.Client.RequestAsync(h.SlotId, h.Subject, h.Renter, CancellationToken.None);
        var hosts = await studios.Client.RequestAsync(studios.SlotId, studios.Subject, studios.Other(host: true, conductor: false), CancellationToken.None);

        Assert.Equal("Неля Унич", theirs.PayerName);
        Assert.Equal(WalkInPaymentKind.Payable, hosts.Kind);
        Assert.Null(hosts.PayerName);
    }

    [Fact]
    public async Task TheRentersCash_IsRecordedAsTheirs_AndSaysWhoTookIt()
    {
        var h = new Harness(studioTakesCash: false);
        Payment? written = null;
        await h.Payments.AddAsync(Arg.Do<Payment>(p => written = p), Arg.Any<CancellationToken>());

        var state = await h.Client.RecordCashAsync(h.SlotId, h.Subject, h.Renter, 10_000, CancellationToken.None);

        Assert.Null(state.ErrorCode);
        Assert.NotNull(written);
        Assert.Equal(10_000, written.AmountKopecks);
        Assert.Equal(PaymentStatus.Accepted, written.Status);
        Assert.Equal(h.Renter, Assert.Single(written.DomainEvents.OfType<PaymentAccepted>()).ConfirmedBy);
    }

    [Fact]
    public async Task TheRentersTerminalCharge_NeverRunsOnTheStudiosTerminal()
    {
        var h = new Harness(studioHasTerminal: true);

        var terminal = await h.Client.StartTerminalChargeAsync(h.SlotId, h.Subject, h.Renter, 30_000, "https://example.test", CancellationToken.None);

        Assert.Equal(DomainErrorCodes.Payment.PosProviderNotConnected, terminal.ErrorCode);
        await h.Payments.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    // D52-X49 — their own terminal; the handoff names the return page, which reads their money by payee (#11731).
    [Fact]
    public async Task TheRentersOwnTerminal_TakesTheirMoney_AndNamesTheReturnPage()
    {
        var h = new Harness(renterHasTerminal: true);
        Payment? written = null;
        await h.Payments.AddAsync(Arg.Do<Payment>(p => written = p), Arg.Any<CancellationToken>());

        var state = await h.Client.RequestAsync(h.SlotId, h.Subject, h.Renter, CancellationToken.None);
        var terminal = await h.Client.StartTerminalChargeAsync(h.SlotId, h.Subject, h.Renter, 30_000, "https://example.test", CancellationToken.None);

        Assert.True(state.HasTerminalRail);
        Assert.Null(terminal.ErrorCode);
        Assert.NotNull(written);
        Assert.Equal(PaymentProvider.MonobankTerminal, written.Provider);
        var link = Assert.IsType<MonobankTerminalDeeplink>(h.Deeplinks.ReceivedCalls().Single(c => c.GetMethodInfo().Name == nameof(IMonobankTerminalDeeplinkBuilder.Build)).GetArguments()[0]);
        Assert.Equal("MT999999", link.TerminalId);
        Assert.Equal($"https://example.test/payments/mono-terminal/return/{written.Id.Value:D}", link.ReturnUrl);
    }

    [Fact]
    public async Task TheStatusOfARentersTerminalCharge_IsReadByThem_ThoughTheyDoNotConduct_AndByNobodyElse()
    {
        var h = new Harness(renterHasTerminal: true);
        var payment = h.ExistingPayment();

        var theirs = await h.Client.GetTerminalChargeStatusAsync(h.SlotId, payment.Id.Value, h.Renter, CancellationToken.None);
        var conductors = await h.Client.GetTerminalChargeStatusAsync(h.SlotId, payment.Id.Value, h.Other(host: true, conductor: true), CancellationToken.None);

        Assert.Equal(nameof(PaymentStatus.Pending), theirs);
        Assert.Null(conductors);
    }

    [Fact]
    public async Task TheOwedSumsOfARentersWalkIns_AreNotReadForAConductor()
    {
        var h = new Harness();

        var forConductor = await h.Client.GetRosterAsync(h.SlotId, [], h.Other(host: false, conductor: true), CancellationToken.None);
        var forRenter = await h.Client.GetRosterAsync(h.SlotId, [], h.Renter, CancellationToken.None);

        Assert.False(forConductor.IsPriced);
        Assert.True(forRenter.IsPriced);
    }

    // A class that became a practitioner's after the booking was made: the order stayed the studio's, so it is the studio's money still.
    [Fact]
    public async Task AnOrderTheStudioIsOwed_OnARentersClass_IsStillTheHostsToTake()
    {
        var h = new Harness(orderIsTheStudios: true);
        Payment? written = null;
        await h.Payments.AddAsync(Arg.Do<Payment>(p => written = p), Arg.Any<CancellationToken>());

        var state = await h.Client.RecordCashAsync(h.SlotId, h.Subject, h.Other(host: true, conductor: false), 30_000, CancellationToken.None);

        Assert.Null(state.ErrorCode);
        Assert.NotNull(written);
    }

    private sealed class Harness
    {
        private readonly TenantId _studio = TenantId.New();
        private readonly ITenantHostResolver _hosts = Substitute.For<ITenantHostResolver>();
        private readonly IAttendanceAdminClient _attendance = Substitute.For<IAttendanceAdminClient>();

        public PlatformActorId Renter { get; } = PlatformActorId.New();
        public Guid SlotId { get; }
        public ClassPaymentSubject Subject { get; }
        public IPaymentRepository Payments { get; } = Substitute.For<IPaymentRepository>();
        public WalkInPaymentClient Client { get; }
        public IMonobankTerminalDeeplinkBuilder Deeplinks { get; } = Substitute.For<IMonobankTerminalDeeplinkBuilder>();
        private readonly Order _order;

        public Payment ExistingPayment()
        {
            var payment = Payment.Create(_studio, _order.Id, _order.ClientId, _order.CurrentSubjectRef, 30_000, "class", SettlementKind.Charge, provider: PaymentProvider.MonobankTerminal);
            Payments.FindAsync(payment.Id, _studio, Arg.Any<CancellationToken>()).Returns(payment);
            return payment;
        }

        public Harness(bool studioTakesCash = true, bool studioHasTerminal = false, bool orderIsTheStudios = false, bool renterHasTerminal = false, bool? renterTakesCash = null)
        {
            var slot = ScheduleSlot.Create(
                _studio, "Ранкова йога", new TimeRange(Start, Start.AddHours(1)), 10, "Yoga", HallId.New(), priceKopecks: 30_000, ownedBy: SlotOwner.Practitioner(Renter));
            SlotId = slot.Id.Value;
            var booking = Booking.CreateForActorOnTenantSlot(
                PlatformActorId.New(), _studio, new BookingSlotId(SlotId), slotOwnerIsPractitioner: true, bookerIsSlotInstructor: false,
                slotStatusIsBookingOpen: true, slotStartUtc: Start, nowUtc: Start.AddDays(-1));
            booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Start.AddDays(-1));
            Subject = ClassPaymentSubject.Booking(booking.Id.Value);

            var slots = Substitute.For<IScheduleSlotRepository>();
            slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);
            var instructors = Substitute.For<IStudioInstructorRepository>();
            instructors.GetByIdsAsync(Arg.Any<IReadOnlyList<StudioInstructorId>>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<StudioInstructor>)[]);
            var bookings = Substitute.For<IBookingRepository>();
            bookings.FindAsync(booking.Id, _studio, Arg.Any<CancellationToken>()).Returns(booking);

            var reference = BookingPaymentOrderId.For(booking.Id.Value);
            var order = Order.Create(
                _studio, orderIsTheStudios ? ConnectionOwner.Studio(_studio) : ConnectionOwner.Practitioner(Renter), PaymentClientId.ForCrmClient(Guid.NewGuid()),
                reference, 30_000, "class", Start.AddDays(-1));
            _order = order;
            var orders = Substitute.For<IOrderRepository>();
            orders.FindBySubjectRefAsync(_studio, reference, Arg.Any<CancellationToken>()).Returns(order);
            orders.FindAsync(order.Id, _studio, Arg.Any<CancellationToken>()).Returns(order);
            Payments.GetByOrderAsync(order.Id, _studio, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Payment>>([]));
            Payments.TrySaveChangesAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>()).Returns(true);

            var policies = Substitute.For<ITenantPaymentPolicyRepository>();
            if (!studioTakesCash)
            {
                var policy = TenantPaymentPolicy.Create(_studio, PaymentTimingPolicy.Off, Start.AddDays(-30));
                policy.SetCashAccepted(false, Start.AddDays(-30));
                policies.FindByTenantAsync(_studio, Arg.Any<CancellationToken>()).Returns(policy);
            }

            var teacherPolicies = Substitute.For<IPractitionerPaymentPolicyRepository>();
            if (renterTakesCash is { } teachersWord)
            {
                var teachersPolicy = PractitionerPaymentPolicy.Create(Renter, Start.AddDays(-30));
                teachersPolicy.Set(null, teachersWord, Start.AddDays(-30));
                teacherPolicies.FindByActorAsync(Renter, Arg.Any<CancellationToken>()).Returns(teachersPolicy);
            }

            var connections = Substitute.For<IPaymentProviderConnectionRepository>();
            IReadOnlyList<PaymentProviderConnection> terminal = studioHasTerminal
                ? [PaymentProviderConnection.Connect(ConnectionOwner.Studio(_studio), PaymentProvider.MonobankTerminal, new ProviderCredential("ciphertext"), null, Guid.NewGuid(), Start.AddDays(-30))]
                : [];
            connections.GetByOwnerAsync(ConnectionOwner.Studio(_studio), Arg.Any<CancellationToken>()).Returns(Task.FromResult(terminal));
            IReadOnlyList<PaymentProviderConnection> own = renterHasTerminal
                ? [PaymentProviderConnection.Connect(ConnectionOwner.Practitioner(Renter), PaymentProvider.MonobankTerminal, new ProviderCredential("ciphertext"), null, Guid.NewGuid(), Start.AddDays(-30))]
                : [];
            connections.GetByOwnerAsync(ConnectionOwner.Practitioner(Renter), Arg.Any<CancellationToken>()).Returns(Task.FromResult(own));
            foreach (var connection in terminal.Concat(own))
                connections.FindAsync(connection.Owner, connection.Provider, Arg.Any<CancellationToken>()).Returns(connection);

            var credentials = Substitute.For<IPaymentProviderCredentialResolver>();
            credentials.ResolveAsync(ConnectionOwner.Practitioner(Renter), PaymentProvider.MonobankTerminal, Arg.Any<CancellationToken>())
                .Returns(new ResolvedProviderCredential(MonobankTerminalCredential.Create("teacherToken", "MT999999").Encode(), IsPlatformFallback: false));
            Deeplinks.IsConfigured.Returns(true);
            Deeplinks.Build(Arg.Any<MonobankTerminalDeeplink>()).Returns("https://terminal.mono.bank/payment/start?id=test");

            var payers = Substitute.For<IPaymentPayerResolver>();
            payers.ResolveFromActorAsync(_studio, Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(PaymentClientId.ForPlatformActor(PlatformActorId.New()));

            var students = Substitute.For<FlowOS.Web.Student.IStudentClient>();
            students.GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(call => Task.FromResult<FlowOS.Modules.Relationships.Application.Queries.StudentProfileDto?>(
                new(Guid.NewGuid(), call.ArgAt<PlatformActorId>(0).Value, "Неля Унич", "Active", [], false, null, new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero))));

            var services = new ServiceCollection()
                .AddSingleton(students)
                .AddSingleton(slots)
                .AddSingleton(instructors)
                .AddSingleton(Substitute.For<IHallRepository>())
                .AddSingleton(_hosts)
                .AddSingleton(bookings)
                .AddSingleton(orders)
                .AddSingleton(Payments)
                .AddSingleton(policies)
                .AddSingleton(teacherPolicies)
                .AddScoped<GetPractitionerPaymentPolicyQueryHandler>()
                .AddSingleton(connections)
                .AddSingleton(payers)
                .AddSingleton(credentials)
                .AddSingleton(Deeplinks)
                .AddSingleton(Substitute.For<IMonobankTerminalApiClient>())
                .AddLogging()
                .AddScoped<InitiatePosChargeHandler>()
                .AddScoped<MarkPosChargeCompletedHandler>()
                .AddScoped<MarkPosChargeFailedHandler>()
                .AddScoped<ConfirmTerminalChargeHandler>()
                .AddScoped<StartMonobankTerminalChargeHandler>()
                .AddSingleton(Substitute.For<IClientRepository>())
                .AddSingleton(Substitute.For<IActOccurrenceRepository>())
                .AddScoped<GetEventDetailHandler>()
                .AddScoped<GetPaymentStatusByOrderIdQueryHandler>()
                .AddScoped<GetTenantPaymentSettingsQueryHandler>()
                .AddScoped<OrderProvisioner>()
                .AddScoped<RecordOfflinePaymentHandler>()
                .BuildServiceProvider();

            Client = new WalkInPaymentClient(services.GetRequiredService<IServiceScopeFactory>(), _attendance, TimeProvider.System, NullLogger<WalkInPaymentClient>.Instance);
        }

        public PlatformActorId Other(bool host, bool conductor)
        {
            var actor = PlatformActorId.New();
            _hosts.IsHostOfTenantAsync(_studio, actor, Arg.Any<CancellationToken>()).Returns(host);
            _attendance.MayConductAsync(_studio.Value, SlotId, actor.Value, Arg.Any<CancellationToken>()).Returns(conductor);
            return actor;
        }
    }
}
