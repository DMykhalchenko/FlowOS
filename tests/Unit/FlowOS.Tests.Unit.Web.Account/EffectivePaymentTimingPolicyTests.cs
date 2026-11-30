// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Security;
using FlowOS.Web.Payments;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #11745 — the payment timing of a class a teacher owns in a hall: her own word first, the hall's when she has set none; a studio's class is the studio's alone.
public class EffectivePaymentTimingPolicyTests
{
    private static readonly DateTimeOffset Anchor = new(2026, 11, 30, 9, 0, 0, TimeSpan.Zero);

    private sealed class Guard : ISpaceOwnerGuard
    {
        public Task<bool> IsOwnerOfAsync(TenantId space, CancellationToken cancellationToken) => Task.FromResult(true);
    }

    private static PaymentProviderConnectionsClient Client(TenantId hall, PaymentTimingPolicy halls, PlatformActorId teacher, PaymentTimingPolicy? teachers)
    {
        var tenantPolicies = Substitute.For<ITenantPaymentPolicyRepository>();
        tenantPolicies.FindByTenantAsync(hall, Arg.Any<CancellationToken>()).Returns(TenantPaymentPolicy.Create(hall, halls, Anchor));
        var teacherPolicies = Substitute.For<IPractitionerPaymentPolicyRepository>();
        if (teachers is not null)
        {
            var own = PractitionerPaymentPolicy.Create(teacher, Anchor);
            own.Set(teachers, null, Anchor);
            teacherPolicies.FindByActorAsync(teacher, Arg.Any<CancellationToken>()).Returns(own);
        }

        var services = new ServiceCollection()
            .AddSingleton(tenantPolicies)
            .AddSingleton(teacherPolicies)
            .AddScoped<GetPaymentTimingPolicyQueryHandler>()
            .AddScoped<GetPractitionerPaymentPolicyQueryHandler>()
            .BuildServiceProvider();
        return new PaymentProviderConnectionsClient(services.GetRequiredService<IServiceScopeFactory>(), new Guard());
    }

    [Theory]
    [InlineData(PaymentTimingPolicy.Required, PaymentTimingPolicy.Off, PaymentTimingPolicy.Required)]
    [InlineData(PaymentTimingPolicy.Off, PaymentTimingPolicy.Required, PaymentTimingPolicy.Off)]
    [InlineData(null, PaymentTimingPolicy.Optional, PaymentTimingPolicy.Optional)]
    public async Task ATeachersClass_TakesHerTimingFirstAndTheHallsWhenNoneIsSet(PaymentTimingPolicy? teachers, PaymentTimingPolicy halls, PaymentTimingPolicy expected)
    {
        var hall = TenantId.New();
        var teacher = PlatformActorId.New();

        var timing = await Client(hall, halls, teacher, teachers).GetEffectivePaymentTimingPolicyAsync(hall.Value, teacher.Value, default);

        Assert.Equal(expected, timing);
    }

    [Fact]
    public async Task AStudiosClass_IsTheStudiosAlone_EvenIfSomeTeacherSetHerOwn()
    {
        var hall = TenantId.New();
        var teacher = PlatformActorId.New();

        var timing = await Client(hall, PaymentTimingPolicy.Optional, teacher, PaymentTimingPolicy.Required).GetEffectivePaymentTimingPolicyAsync(hall.Value, null, default);

        Assert.Equal(PaymentTimingPolicy.Optional, timing);
    }
}
