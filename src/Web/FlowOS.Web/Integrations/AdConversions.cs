// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components;
using Microsoft.JSInterop;

namespace FlowOS.Web.Integrations;

// A circuit has no HttpContext, so the visitor key is read through the same module that made it (ad-consent.js).
internal sealed class AdConversions(IJSRuntime js, AdConversionRecorder recorder, ILogger<AdConversions> logger) : IAdConversions
{
    public async Task BookedAsync(Guid slotId, Guid bookingId) => await recorder.BookedAsync(await VisitorAsync(), slotId, bookingId);

    public async Task MembershipRequestedAsync(TenantId space, Guid purchaseId) => await recorder.MembershipRequestedAsync(await VisitorAsync(), space, purchaseId);

    public async Task TeacherGiftOrderedAsync(PlatformActorId teacher, Guid orderId) => await recorder.TeacherGiftOrderedAsync(await VisitorAsync(), teacher, orderId);

    private async Task<Guid?> VisitorAsync()
    {
        if (!recorder.IsOn)
            return null;

        try
        {
            await using var module = await OptionalJsModule.ImportAsync(js, "ad-consent", logger);
            return AdVisitorCookie.Parse(await OptionalJsModule.InvokeAsync<string>(module, logger, "known"));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "The ad visitor key could not be read; nothing is recorded.");
            return null;
        }
    }
}
