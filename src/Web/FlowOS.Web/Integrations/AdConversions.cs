// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components;
using Microsoft.JSInterop;

namespace FlowOS.Web.Integrations;

// A circuit has no HttpContext, so the switch, the cookie refusal and the visitor key are the browser's to answer (the browser module ad-privacy).
internal sealed class AdConversions(IJSRuntime js, IAdPrivacyClient privacy, AdConversionRecorder recorder, ILogger<AdConversions> logger) : IAdConversions
{
    public async Task BookedAsync(Guid slotId, Guid bookingId) => await recorder.BookedAsync(await VisitorAsync(), slotId, bookingId);

    public async Task MembershipRequestedAsync(TenantId space, Guid purchaseId) => await recorder.MembershipRequestedAsync(await VisitorAsync(), space, purchaseId);

    public async Task TeacherGiftOrderedAsync(PlatformActorId teacher, Guid orderId) => await recorder.TeacherGiftOrderedAsync(await VisitorAsync(), teacher, orderId);

    /// <summary>What the browser answers: no object when the switch is off or marketing is refused.</summary>
    internal sealed record Browser(string? Key, string? UserAgent);

    private async Task<AdVisitor?> VisitorAsync()
    {
        if (!recorder.IsOn)
            return null;

        try
        {
            if (await privacy.ArrivedForAsync(CancellationToken.None) is not { } owner)
                return null;

            await using var module = await OptionalJsModule.ImportAsync(js, "ad-privacy", logger);
            var browser = await OptionalJsModule.InvokeAsync<Browser>(module, logger, "visitor", owner.RecipientKey);
            return AdDoor.ParseKey(browser?.Key) is { } key ? new AdVisitor(owner.RecipientKey, key, owner.ClickId, browser!.UserAgent) : null;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "The visitor of an ad could not be read; nothing is recorded.");
            return null;
        }
    }
}
