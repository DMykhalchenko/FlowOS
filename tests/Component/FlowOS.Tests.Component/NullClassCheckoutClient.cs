using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Web.Payments;

namespace FlowOS.Tests.Component;

// #6443 — for tests that render CheckoutPage without exercising the class-bound path: no classes to pick
// (FlowClassCheckoutPicker renders its empty state), any subject resolution refused — unreachable when
// nothing is ever selected. Explicit rather than an NSubstitute default, matching NullWalkInPaymentClient.
internal sealed class NullClassCheckoutClient : IClassCheckoutClient
{
    public Task<IReadOnlyList<CheckoutableOccurrenceDto>> GetOccurrencesAsync(TenantId tenantId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<CheckoutableOccurrenceDto>>([]);

    public Task<ClassCheckoutSubjectResult> ResolveSubjectAsync(
        TenantId tenantId, Guid slotId, Guid clientId, PlatformActorId actor, CancellationToken cancellationToken)
        => Task.FromResult(ClassCheckoutSubjectResult.Refused("schedule.slot_not_found"));

    public Task<IReadOnlyList<ClientDto>> GetAttendeesAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<ClientDto>>([]);
}
