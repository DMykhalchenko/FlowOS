// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Modules.Integrations.Domain.AdsConversions;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Integrations;

// #13976 / DEC-456 — notes that a visitor of a Meta ad booked or asked to buy. Called from the public doors only, where the visitor acted
// themselves: a booking a host makes has no visitor behind it. Never fails the door: the booking or the purchase is already made.
public sealed class AdConversionRecorder(IServiceScopeFactory scopeFactory, IReleaseFlagGate flags, ILogger<AdConversionRecorder> logger)
{
    public bool IsOn => flags.IsEnabled(ReleaseFlags.IntegrationsAdsConversions);

    public Task BookedAsync(AdVisitor? visitor, Guid slotId, Guid bookingId) => RecordAsync(visitor, AdsConversionKind.Booking, bookingId, async services =>
    {
        // The class's owner and never its place: a class in a rented hall carries the hall's tenant (rule 1).
        var slot = await services.GetRequiredService<IScheduleSlotRepository>().FindByIdAsync(new ScheduleSlotId(slotId), CancellationToken.None).ConfigureAwait(false);
        return slot?.Owner.Kind switch
        {
            SlotOwnerKind.Studio => new AdsRecipient.Space(new TenantId(slot.Owner.Id)),
            SlotOwnerKind.Practitioner => new AdsRecipient.Teacher(new PlatformActorId(slot.Owner.Id)),
            _ => null,
        };
    });

    public Task MembershipRequestedAsync(AdVisitor? visitor, TenantId space, Guid purchaseId) =>
        RecordAsync(visitor, AdsConversionKind.MembershipPurchase, purchaseId, _ => Task.FromResult<AdsRecipient?>(new AdsRecipient.Space(space)));

    public Task TeacherGiftOrderedAsync(AdVisitor? visitor, PlatformActorId teacher, Guid orderId) =>
        RecordAsync(visitor, AdsConversionKind.TeacherGiftOrder, orderId, _ => Task.FromResult<AdsRecipient?>(new AdsRecipient.Teacher(teacher)));

    private async Task RecordAsync(AdVisitor? visitor, AdsConversionKind kind, Guid subjectId, Func<IServiceProvider, Task<AdsRecipient?>> recipientOf)
    {
        if (visitor is null || !IsOn)
            return;

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            if (await recipientOf(scope.ServiceProvider).ConfigureAwait(false) is not { } recipient)
                return;

            // An ad of one owner never counts a booking with another.
            if (AdsRecipientKey.Of(recipient) != visitor.RecipientKey)
                return;

            await scope.ServiceProvider.GetRequiredService<AllowAdClickHandler>()
                .HandleAsync(new AllowAdClickCommand(recipient, visitor.Key, visitor.ClickId, visitor.UserAgent), CancellationToken.None)
                .ConfigureAwait(false);
            await scope.ServiceProvider.GetRequiredService<RecordAdsConversionHandler>()
                .HandleAsync(new RecordAdsConversionCommand(recipient, visitor.Key, kind, subjectId), CancellationToken.None)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "An ad conversion of kind {Kind} was not recorded; the person's own action stands.", kind);
        }
    }
}
