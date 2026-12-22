// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Payments;

// #11745 — a teacher's own payment rules (board TeacherPayRules): the timing of her classes and whether she takes cash. Each is null while she has not set it; the space's governs the timing then.
public interface IPractitionerPaymentRulesClient
{
    Task<PractitionerPaymentPolicyView> GetAsync(Guid actorId, CancellationToken cancellationToken);
    Task SetAsync(Guid actorId, PaymentTimingPolicy? timing, bool? cashAccepted, CancellationToken cancellationToken);
}
