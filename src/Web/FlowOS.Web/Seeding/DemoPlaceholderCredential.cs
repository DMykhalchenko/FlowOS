using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Seeding;

/// <summary>
/// #3881/#3906 — replaces a demo tenant's retired LiqPay placeholder with the declared one
/// (<see cref="LiqPayCredential.Placeholder"/>), on every seed run rather than at provisioning.
/// </summary>
/// <remarks>
/// <para>
/// It runs on every boot because both demo scenarios connect their provider inside their create-once
/// half, so a credential changed there reaches only databases that do not have the tenant yet — never
/// the one the bug was reported on. Exactly the shape the reference seed learned three times
/// (#3653/#3721/#3724).
/// </para>
/// <para>
/// It replaces ONLY the exact string the seed itself wrote. A demo tenant is where someone would
/// reasonably connect real sandbox keys by hand to walk a live checkout, and a seed that reasserted its
/// own value on every boot would silently undo that.
/// </para>
/// <para>
/// #3906 — it calls <see cref="PaymentProviderConnection.RotateCredential"/> through the repository, and
/// neither of the two obvious handlers, which is the decision worth stating. `ConnectPaymentProviderHandler`
/// reaches `Reconnect`, which REFUSES an already-Connected row (`payment.provider_already_connected`,
/// INV-PAY-009) — the first attempt at this fix used it and threw on every boot, leaving the tenant on the
/// old key. `RotatePaymentProviderCredentialHandler` refuses while ANY payment on the tenant is Pending
/// (INV-PAY-012), and `demo-stand` carries exactly that: Pending rows left by the refused checkouts #3881
/// is about. So both paths leave the fix inert on the only tenants it exists for.
/// </para>
/// <para>
/// INV-PAY-012's reason is that rotating mid-flight breaks signature verification for a callback still in
/// transit. **No callback can be in transit for a credential LiqPay never accepted** — the checkout it
/// signed was rejected at `public_key_not_found`, which is the whole of #3881 — so the invariant's reason
/// cannot apply to the value being replaced here. The aggregate's own guard (must be Connected) is
/// respected, and the gate above means the only credential this can ever overwrite is one this seed wrote
/// and LiqPay refused.
/// </para>
/// </remarks>
internal static class DemoPlaceholderCredential
{
    public static async Task ReplaceRetiredAsync(
        IServiceProvider services,
        TenantId tenantId,
        string retiredPublicKey,
        string placeholderLabel,
        CancellationToken cancellationToken)
    {
        string? publicKey;
        try
        {
            publicKey = (await services.GetRequiredService<IPaymentProviderCredentialResolver>()
                .ResolveAsync(tenantId, PaymentProvider.LiqPay, cancellationToken).ConfigureAwait(false)).PublicKey;
        }
        catch (InvalidOperationException)
        {
            // No connection on this tenant — provisioning's business, not this method's.
            return;
        }

        if (publicKey != retiredPublicKey)
            return;

        var repository = services.GetRequiredService<IPaymentProviderConnectionRepository>();
        var connection = await repository.FindAsync(tenantId, PaymentProvider.LiqPay, cancellationToken).ConfigureAwait(false);
        if (connection is null)
            return;

        var plaintext = LiqPayCredential.Placeholder(placeholderLabel).Encode();
        var ciphertext = services.GetRequiredService<ICredentialEncryptionService>().Encrypt(plaintext, tenantId);

        connection.RotateCredential(new ProviderCredential(ciphertext), DateTimeOffset.UtcNow);
        await repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        services.GetRequiredService<ILoggerFactory>()
            .CreateLogger(typeof(DemoPlaceholderCredential))
            .LogInformation(
                "Seeding: replaced the retired LiqPay placeholder on tenant {TenantId} with the declared one (#3881)",
                tenantId.Value);
    }
}
