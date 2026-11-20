// SPDX-License-Identifier: Apache-2.0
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
/// <para>
/// #3940 — a hand-connected key is never asserted safe, only NAMED as one the seed does not own. A shape
/// check ("looks like a sandbox key") was considered and rejected the same way <see cref="LiqPayCredential"/>
/// itself already rejected one: `sandbox_` is one of LiqPay's own live-key modes, so a predicate built on
/// it could clear a real merchant credential as readily as a fixture. The only thing this method can
/// verify without guessing is <see cref="LiqPayCredential.IsPlaceholderKey"/> — the declared marker — so a
/// tenant on neither the retired string nor that marker gets a warning log naming it, not a classification
/// of what the key actually is.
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
                .ResolveAsync(ConnectionOwner.Studio(tenantId), PaymentProvider.LiqPay, cancellationToken).ConfigureAwait(false)).PublicKey;
        }
        catch (InvalidOperationException)
        {
            // No connection on this tenant — provisioning's business, not this method's.
            return;
        }

        if (publicKey != retiredPublicKey)
        {
            // #3940 — this is the one thing the seed can honestly say about a hand-connected key, and no
            // more. LiqPayCredential's own remarks already rejected a shape/prefix check (`sandbox_` is one
            // of LiqPay's own live modes, so a check built on it could clear a real merchant key) — so the
            // only reliable signal left is the declared PlaceholderPrefix marker itself. A demo tenant
            // that's neither on the retired string above nor on that marker is on a key someone connected
            // by hand; whether it's sandbox or real cannot be told from its shape, and is not asserted here.
            if (!LiqPayCredential.IsPlaceholderKey(publicKey))
            {
                services.GetRequiredService<ILoggerFactory>()
                    .CreateLogger(typeof(DemoPlaceholderCredential))
                    .LogWarning(
                        "Seeding: tenant {TenantId} carries a non-placeholder LiqPay credential - hand-connected, " +
                        "sandbox or real cannot be told apart by shape (#3940)",
                        tenantId.Value);
            }

            return;
        }

        var repository = services.GetRequiredService<IPaymentProviderConnectionRepository>();
        var connection = await repository.FindAsync(ConnectionOwner.Studio(tenantId), PaymentProvider.LiqPay, cancellationToken).ConfigureAwait(false);
        if (connection is null)
            return;

        var plaintext = LiqPayCredential.Placeholder(placeholderLabel).Encode();
        var ciphertext = services.GetRequiredService<ICredentialEncryptionService>().Encrypt(plaintext, ConnectionOwner.Studio(tenantId));

        connection.RotateCredential(new ProviderCredential(ciphertext), SeedClock.Now(services));
        await repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        services.GetRequiredService<ILoggerFactory>()
            .CreateLogger(typeof(DemoPlaceholderCredential))
            .LogInformation(
                "Seeding: replaced the retired LiqPay placeholder on tenant {TenantId} with the declared one (#3881)",
                tenantId.Value);
    }
}
